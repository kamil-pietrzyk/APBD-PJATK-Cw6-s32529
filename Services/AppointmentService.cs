using APBD_PJATK_Cw6_s32529.DTOs;
using Microsoft.Data.SqlClient;

namespace APBD_PJATK_Cw6_s32529.Services;

public class AppointmentService : IAppointmentService
{
    private readonly string _connectionString;

    public AppointmentService(IConfiguration configuration)
    {
        // Od razu w konstruktorze wyciągamy string i zapisujemy w prywatnym polu
        _connectionString = configuration.GetConnectionString("DefaultConnection")
                            ?? throw new InvalidOperationException("Connection string is missing.");
    }

    // Prywatna metoda pomocnicza - "Fabryka połączeń"
    private async Task<SqlConnection> GetOpenConnectionAsync()
    {
        var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async Task<IEnumerable<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName)
    {
        var appointments = new List<AppointmentListDto>();

        await using var connection = await GetOpenConnectionAsync();

        var query = """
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
                    """;

        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@Status", status ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@PatientLastName", patientLastName ?? (object)DBNull.Value);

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

    public async Task<AppointmentDetailsDto?> GetAppointmentAsync(int idAppointment)
    {
        await using var connection = await GetOpenConnectionAsync();

        var query = """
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
                        d.LicenseNumber AS DoctorLicenseNumber
                    FROM dbo.Appointments a
                    JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                    JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
                    WHERE a.IdAppointment = @IdAppointment;
                    """;

        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            return new AppointmentDetailsDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes"))
                    ? null
                    : reader.GetString(reader.GetOrdinal("InternalNotes")),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
                PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
                PatientPhoneNumber = reader.GetString(reader.GetOrdinal("PatientPhoneNumber")),
                DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
                DoctorLicenseNumber = reader.GetString(reader.GetOrdinal("DoctorLicenseNumber"))
            };
        }

        // Jeśli baza nic nie zwróciła, zwracamy null
        return null;
    }

    public async Task<int> CreateAppointmentAsync(CreateAppointmentRequestDto request)
    {
        // 1. Walidacja daty
        if (request.AppointmentDate < DateTime.UtcNow)
            throw new ArgumentException("Data wizyty nie może być z przeszłości.");

        await using var connection = await GetOpenConnectionAsync();

        // 2. Sprawdzenie czy pacjent istnieje i jest aktywny
        var patientCheckQuery = "SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient";
        await using var patientCmd = new SqlCommand(patientCheckQuery, connection);
        patientCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);

        var patientIsActive = await patientCmd.ExecuteScalarAsync();
        if (patientIsActive == null) throw new KeyNotFoundException("Pacjent nie istnieje.");
        if (!(bool)patientIsActive) throw new InvalidOperationException("Pacjent jest nieaktywny.");

        // 3. Sprawdzenie czy lekarz istnieje i jest aktywny
        var doctorCheckQuery = "SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor";
        await using var doctorCmd = new SqlCommand(doctorCheckQuery, connection);
        doctorCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);

        var doctorIsActive = await doctorCmd.ExecuteScalarAsync();
        if (doctorIsActive == null) throw new KeyNotFoundException("Lekarz nie istnieje.");
        if (!(bool)doctorIsActive) throw new InvalidOperationException("Lekarz jest nieaktywny.");

        // 4. Sprawdzenie konfliktu terminu
        var conflictQuery = """
                            SELECT COUNT(1) FROM dbo.Appointments 
                            WHERE IdDoctor = @IdDoctor AND AppointmentDate = @Date AND Status = 'Scheduled'
                            """;
        await using var conflictCmd = new SqlCommand(conflictQuery, connection);
        conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        conflictCmd.Parameters.AddWithValue("@Date", request.AppointmentDate);

        var conflictResult = await conflictCmd.ExecuteScalarAsync();
        int conflicts = Convert.ToInt32(conflictResult);
        if (conflicts > 0) throw new InvalidOperationException("Lekarz ma już zaplanowaną wizytę w tym terminie.");

        // 5. Jeśli wszystko OK - dodajemy wizytę
        var insertQuery = """
                          INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                          OUTPUT INSERTED.IdAppointment
                          VALUES (@IdPatient, @IdDoctor, @AppointmentDate, 'Scheduled', @Reason);
                          """;
        await using var insertCmd = new SqlCommand(insertQuery, connection);
        insertCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        insertCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        insertCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        insertCmd.Parameters.AddWithValue("@Reason", request.Reason);

        // OUTPUT INSERTED.IdAppointment (chcemy dostać nowe ID)
        var insertResult = await insertCmd.ExecuteScalarAsync();

        if (insertResult == null)
        {
            throw new Exception("Błąd serwera: Nie udało się pobrać ID nowo utworzonej wizyty.");
        }

        return Convert.ToInt32(insertResult);
    }

    public async Task<AppointmentDetailsDto?> UpdateAppointmentAsync(int idAppointment,
        UpdateAppointmentRequestDto request)
    {
        await using var connection = await GetOpenConnectionAsync();

        // 1. Sprawdzamy, czy wizyta w ogóle istnieje i pobieramy jej aktualny stan
        var currentAppointmentQuery = "SELECT AppointmentDate, Status FROM dbo.Appointments WHERE IdAppointment = @Id";
        await using var currentCmd = new SqlCommand(currentAppointmentQuery, connection);
        currentCmd.Parameters.AddWithValue("@Id", idAppointment);

        await using var currentReader = await currentCmd.ExecuteReaderAsync();
        if (!await currentReader.ReadAsync())
        {
            throw new KeyNotFoundException($"Wizyta o ID {idAppointment} nie istnieje.");
        }

        var currentDate = currentReader.GetDateTime(currentReader.GetOrdinal("AppointmentDate"));
        var currentStatus = currentReader.GetString(currentReader.GetOrdinal("Status"));
        
        await currentReader.CloseAsync();

        // 2. Zakończona wizyta = zablokowana data
        if (currentStatus == "Completed" && currentDate != request.AppointmentDate)
        {
            throw new ArgumentException("Nie można zmienić terminu wizyty, która została już zakończona.");
        }

        // 3. Sprawdzenie pacjenta
        var patientCmd = new SqlCommand("SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient", connection);
        patientCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        var patientResult = await patientCmd.ExecuteScalarAsync();

        if (patientResult == null) throw new KeyNotFoundException("Pacjent nie istnieje.");
        if (!Convert.ToBoolean(patientResult)) throw new InvalidOperationException("Pacjent jest nieaktywny.");

        // 4. Sprawdzenie lekarza
        var doctorCmd = new SqlCommand("SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor", connection);
        doctorCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        var doctorResult = await doctorCmd.ExecuteScalarAsync();

        if (doctorResult == null) throw new KeyNotFoundException("Lekarz nie istnieje.");
        if (!Convert.ToBoolean(doctorResult)) throw new InvalidOperationException("Lekarz jest nieaktywny.");

        // 5. Sprawdzenie konfliktów (bez aktualnie edytowanej wizyty)
        var conflictQuery = """
                            SELECT COUNT(1) FROM dbo.Appointments 
                            WHERE IdDoctor = @IdDoctor 
                              AND AppointmentDate = @AppointmentDate 
                              AND Status = 'Scheduled'
                              AND IdAppointment != @IdAppointment
                            """;
        await using var conflictCmd = new SqlCommand(conflictQuery, connection);
        conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        conflictCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        conflictCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);

        var conflictResult = await conflictCmd.ExecuteScalarAsync();
        if (Convert.ToInt32(conflictResult) > 0)
        {
            throw new InvalidOperationException("Lekarz ma już inną zaplanowaną wizytę w tym terminie.");
        }

        // 6. Ostateczny zapis
        var updateQuery = """
                          UPDATE dbo.Appointments
                          SET IdPatient = @IdPatient,
                              IdDoctor = @IdDoctor,
                              AppointmentDate = @AppointmentDate,
                              Status = @Status,
                              Reason = @Reason,
                              InternalNotes = @InternalNotes
                          WHERE IdAppointment = @IdAppointment;
                          """;

        await using var updateCmd = new SqlCommand(updateQuery, connection);
        updateCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        updateCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        updateCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        updateCmd.Parameters.AddWithValue("@Status", request.Status);
        updateCmd.Parameters.AddWithValue("@Reason", request.Reason);
        updateCmd.Parameters.AddWithValue("@InternalNotes", request.InternalNotes ?? (object)DBNull.Value);
        updateCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        await updateCmd.ExecuteNonQueryAsync();

        // 7. Zwracamy świeżo zaktualizowane dane
        return await GetAppointmentAsync(idAppointment);
    }
    
    public async Task DeleteAppointmentAsync(int idAppointment)
    {
        await using var connection = await GetOpenConnectionAsync();
        
        var checkQuery = "SELECT Status FROM dbo.Appointments WHERE IdAppointment = @Id";
        await using var checkCmd = new SqlCommand(checkQuery, connection);
        checkCmd.Parameters.AddWithValue("@Id", idAppointment);
    
        var status = (string?)await checkCmd.ExecuteScalarAsync();
        if (status == null) throw new KeyNotFoundException($"Wizyta o ID {idAppointment} nie istnieje.");
        if (status == "Completed") throw new InvalidOperationException("Nie można usunąć zakończonej wizyty.");

        var query = "DELETE FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        // Wykonujemy zapytanie i od razu sprawdzamy, ile wierszy usunęło
        var rowsAffected = await command.ExecuteNonQueryAsync();
        
        if (rowsAffected == 0)
        {
            throw new KeyNotFoundException($"Wizyta o ID {idAppointment} nie istnieje, więc nie można jej usunąć.");
        }
    }
}