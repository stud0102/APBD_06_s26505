# ClinicAdoNetApi

Projekt REST API dla wizyt w przychodni zrobiony w ASP.NET Core Web API.  
Do komunikacji z bazą danych użyte jest ADO.NET oraz `Microsoft.Data.SqlClient`.

## Co jest w projekcie

- `AppointmentsController` z endpointami CRUD,
- DTO do requestów i response,
- `AppointmentService` z zapytaniami SQL,
- parametryzowane zapytania SQL,
- obsługa kodów: 200, 201, 204, 400, 404, 409,
- plik `.http` do testowania endpointów,
- `.gitignore`.

## Baza danych

Najpierw trzeba uruchomić skrypt tworzący bazę `ClinicAdoNet` oraz dane testowe.

## Connection string

Connection string znajduje się w pliku `appsettings.json`:

```json
"DefaultConnection": "Server=localhost,1433;Database=ClinicAdoNet;User Id=sa;Password=YourStrong@Passw0rd;TrustServerCertificate=True"
```

W razie potrzeby trzeba zmienić login, hasło albo adres serwera SQL Server.

## Uruchomienie

W Visual Studio można otworzyć plik:

```text
ClinicAdoNetApi.sln
```

Potem wystarczy uruchomić projekt przyciskiem Start.

Można też uruchomić z terminala:

```bash
dotnet restore
dotnet run
```

Swagger powinien otworzyć się automatycznie. Można też wejść ręcznie na:

```text
http://localhost:5010/swagger
```

## Endpointy

```text
GET    /api/appointments
GET    /api/appointments?status=Scheduled
GET    /api/appointments?patientLastName=Kowalska
GET    /api/appointments/{idAppointment}
POST   /api/appointments
PUT    /api/appointments/{idAppointment}
DELETE /api/appointments/{idAppointment}
```

## Przykład POST

```json
{
  "idPatient": 1,
  "idDoctor": 2,
  "appointmentDate": "2026-08-20T10:30:00",
  "reason": "Control visit"
}
```
