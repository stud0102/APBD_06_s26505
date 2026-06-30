using ClinicAdoNetApi.DTOs;
using ClinicAdoNetApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClinicAdoNetApi.Controllers;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController : ControllerBase
{
    private readonly AppointmentService _service;

    public AppointmentsController(AppointmentService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<List<AppointmentListDto>>> GetAppointments(
        [FromQuery] string? status,
        [FromQuery] string? patientLastName)
    {
        var appointments = await _service.GetAppointmentsAsync(status, patientLastName);
        return Ok(appointments);
    }

    [HttpGet("{idAppointment:int}")]
    public async Task<ActionResult<AppointmentDetailsDto>> GetAppointmentById(int idAppointment)
    {
        var appointment = await _service.GetAppointmentByIdAsync(idAppointment);

        if (appointment is null)
            return NotFound(new ErrorResponseDto { Message = "Wizyta nie istnieje." });

        return Ok(appointment);
    }

    [HttpPost]
    public async Task<IActionResult> CreateAppointment(CreateAppointmentRequestDto dto)
    {
        var result = await _service.CreateAppointmentAsync(dto);

        if (!result.Success)
        {
            var error = new ErrorResponseDto { Message = result.Error ?? "Nie udało się dodać wizyty." };
            return result.Conflict ? Conflict(error) : BadRequest(error);
        }

        return CreatedAtAction(
            nameof(GetAppointmentById),
            new { idAppointment = result.NewId },
            new { idAppointment = result.NewId });
    }

    [HttpPut("{idAppointment:int}")]
    public async Task<IActionResult> UpdateAppointment(int idAppointment, UpdateAppointmentRequestDto dto)
    {
        var result = await _service.UpdateAppointmentAsync(idAppointment, dto);

        if (result.NotFound)
            return NotFound(new ErrorResponseDto { Message = "Wizyta nie istnieje." });

        if (!result.Success)
        {
            var error = new ErrorResponseDto { Message = result.Error ?? "Nie udało się zaktualizować wizyty." };
            return result.Conflict ? Conflict(error) : BadRequest(error);
        }

        return Ok(new { message = "Wizyta została zaktualizowana." });
    }

    [HttpDelete("{idAppointment:int}")]
    public async Task<IActionResult> DeleteAppointment(int idAppointment)
    {
        var result = await _service.DeleteAppointmentAsync(idAppointment);

        if (result.NotFound)
            return NotFound(new ErrorResponseDto { Message = "Wizyta nie istnieje." });

        if (!result.Success)
            return Conflict(new ErrorResponseDto { Message = result.Error ?? "Nie można usunąć wizyty." });

        return NoContent();
    }
}
