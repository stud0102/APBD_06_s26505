using System.Data;
using ClinicAdoNetApi.DTOs;
using Microsoft.Data.SqlClient;

namespace ClinicAdoNetApi.Services;

public class AppointmentService
{
    private readonly string _connectionString;

    public AppointmentService(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    public async Task<List<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName)
    {
        var appointments = new List<AppointmentListDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                p.FirstName + N' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            WHERE (@Status IS NULL OR a.Status = @Status)
              AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
            ORDER BY a.AppointmentDate;
            """, connection);

        command.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value =
            string.IsNullOrWhiteSpace(status) ? DBNull.Value : status;
        command.Parameters.Add("@PatientLastName", SqlDbType.NVarChar, 80).Value =
            string.IsNullOrWhiteSpace(patientLastName) ? DBNull.Value : patientLastName;

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            appointments.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
            });
        }

        return appointments;
    }

    public async Task<AppointmentDetailsDto?> GetAppointmentByIdAsync(int idAppointment)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                a.InternalNotes,
                a.CreatedAt,
                p.FirstName + N' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail,
                p.PhoneNumber AS PatientPhoneNumber,
                d.FirstName + N' ' + d.LastName AS DoctorFullName,
                d.LicenseNumber AS DoctorLicenseNumber,
                s.Name AS SpecializationName
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
            JOIN dbo.Specializations s ON s.IdSpecialization = d.IdSpecialization
            WHERE a.IdAppointment = @IdAppointment;
            """, connection);

        command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return null;

        return new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
            AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
            Status = reader.GetString(reader.GetOrdinal("Status")),
            Reason = reader.GetString(reader.GetOrdinal("Reason")),
            InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes")) ? null : reader.GetString(reader.GetOrdinal("InternalNotes")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
            PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
            PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
            PatientPhoneNumber = reader.GetString(reader.GetOrdinal("PatientPhoneNumber")),
            DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
            DoctorLicenseNumber = reader.GetString(reader.GetOrdinal("DoctorLicenseNumber")),
            SpecializationName = reader.GetString(reader.GetOrdinal("SpecializationName"))
        };
    }

    public async Task<(bool Success, string? Error, int? NewId, bool Conflict)> CreateAppointmentAsync(CreateAppointmentRequestDto dto)
    {
        if (dto.AppointmentDate < DateTime.UtcNow)
            return (false, "Termin wizyty nie może być w przeszłości.", null, false);

        if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 250)
            return (false, "Opis wizyty jest wymagany i może mieć maksymalnie 250 znaków.", null, false);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        if (!await PatientExistsAndIsActiveAsync(connection, dto.IdPatient))
            return (false, "Pacjent nie istnieje albo nie jest aktywny.", null, false);

        if (!await DoctorExistsAndIsActiveAsync(connection, dto.IdDoctor))
            return (false, "Lekarz nie istnieje albo nie jest aktywny.", null, false);

        if (await HasDoctorConflictAsync(connection, dto.IdDoctor, dto.AppointmentDate, null))
            return (false, "Lekarz ma już zaplanowaną wizytę w tym terminie.", null, true);

        await using var command = new SqlCommand("""
            INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
            OUTPUT INSERTED.IdAppointment
            VALUES (@IdPatient, @IdDoctor, @AppointmentDate, N'Scheduled', @Reason);
            """, connection);

        command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
        command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = dto.AppointmentDate;
        command.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = dto.Reason;

        var newId = (int)(await command.ExecuteScalarAsync())!;
        return (true, null, newId, false);
    }

    public async Task<(bool Success, string? Error, bool NotFound, bool Conflict)> UpdateAppointmentAsync(int idAppointment, UpdateAppointmentRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 250)
            return (false, "Opis wizyty jest wymagany i może mieć maksymalnie 250 znaków.", false, false);

        if (dto.InternalNotes is not null && dto.InternalNotes.Length > 500)
            return (false, "Notatki wewnętrzne mogą mieć maksymalnie 500 znaków.", false, false);

        var allowedStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
        if (!allowedStatuses.Contains(dto.Status))
            return (false, "Status musi mieć wartość: Scheduled, Completed albo Cancelled.", false, false);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var current = await GetCurrentAppointmentAsync(connection, idAppointment);
        if (current is null)
            return (false, null, true, false);

        if (!await PatientExistsAndIsActiveAsync(connection, dto.IdPatient))
            return (false, "Pacjent nie istnieje albo nie jest aktywny.", false, false);

        if (!await DoctorExistsAndIsActiveAsync(connection, dto.IdDoctor))
            return (false, "Lekarz nie istnieje albo nie jest aktywny.", false, false);

        if (current.Value.Status == "Completed" && current.Value.AppointmentDate != dto.AppointmentDate)
            return (false, "Nie można zmienić terminu wizyty zakończonej.", false, true);

        if (await HasDoctorConflictAsync(connection, dto.IdDoctor, dto.AppointmentDate, idAppointment))
            return (false, "Lekarz ma już zaplanowaną wizytę w tym terminie.", false, true);

        await using var command = new SqlCommand("""
            UPDATE dbo.Appointments
            SET IdPatient = @IdPatient,
                IdDoctor = @IdDoctor,
                AppointmentDate = @AppointmentDate,
                Status = @Status,
                Reason = @Reason,
                InternalNotes = @InternalNotes
            WHERE IdAppointment = @IdAppointment;
            """, connection);

        command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
        command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
        command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = dto.AppointmentDate;
        command.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = dto.Status;
        command.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = dto.Reason;
        command.Parameters.Add("@InternalNotes", SqlDbType.NVarChar, 500).Value =
            string.IsNullOrWhiteSpace(dto.InternalNotes) ? DBNull.Value : dto.InternalNotes;

        await command.ExecuteNonQueryAsync();
        return (true, null, false, false);
    }

    public async Task<(bool Success, string? Error, bool NotFound, bool Conflict)> DeleteAppointmentAsync(int idAppointment)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var current = await GetCurrentAppointmentAsync(connection, idAppointment);
        if (current is null)
            return (false, null, true, false);

        if (current.Value.Status == "Completed")
            return (false, "Nie można usunąć wizyty zakończonej.", false, true);

        await using var command = new SqlCommand("""
            DELETE FROM dbo.Appointments
            WHERE IdAppointment = @IdAppointment;
            """, connection);

        command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
        await command.ExecuteNonQueryAsync();

        return (true, null, false, false);
    }

    private static async Task<bool> PatientExistsAndIsActiveAsync(SqlConnection connection, int idPatient)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(1)
            FROM dbo.Patients
            WHERE IdPatient = @IdPatient AND IsActive = 1;
            """, connection);

        command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = idPatient;
        var count = (int)(await command.ExecuteScalarAsync())!;
        return count > 0;
    }

    private static async Task<bool> DoctorExistsAndIsActiveAsync(SqlConnection connection, int idDoctor)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(1)
            FROM dbo.Doctors
            WHERE IdDoctor = @IdDoctor AND IsActive = 1;
            """, connection);

        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = idDoctor;
        var count = (int)(await command.ExecuteScalarAsync())!;
        return count > 0;
    }

    private static async Task<bool> HasDoctorConflictAsync(SqlConnection connection, int idDoctor, DateTime appointmentDate, int? ignoredAppointmentId)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(1)
            FROM dbo.Appointments
            WHERE IdDoctor = @IdDoctor
              AND AppointmentDate = @AppointmentDate
              AND Status = N'Scheduled'
              AND (@IgnoredAppointmentId IS NULL OR IdAppointment <> @IgnoredAppointmentId);
            """, connection);

        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = idDoctor;
        command.Parameters.Add("@AppointmentDate", SqlDbType.DateTime2).Value = appointmentDate;
        command.Parameters.Add("@IgnoredAppointmentId", SqlDbType.Int).Value =
            ignoredAppointmentId.HasValue ? ignoredAppointmentId.Value : DBNull.Value;

        var count = (int)(await command.ExecuteScalarAsync())!;
        return count > 0;
    }

    private static async Task<(string Status, DateTime AppointmentDate)?> GetCurrentAppointmentAsync(SqlConnection connection, int idAppointment)
    {
        await using var command = new SqlCommand("""
            SELECT Status, AppointmentDate
            FROM dbo.Appointments
            WHERE IdAppointment = @IdAppointment;
            """, connection);

        command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        return (
            reader.GetString(reader.GetOrdinal("Status")),
            reader.GetDateTime(reader.GetOrdinal("AppointmentDate"))
        );
    }
}
