using APBD_PJATK_Cw6_s32529.DTOs;

namespace APBD_PJATK_Cw6_s32529.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName);
    
    Task<AppointmentDetailsDto?> GetAppointmentAsync(int idAppointment);
    
    Task<int> CreateAppointmentAsync(CreateAppointmentRequestDto request);
    
    Task<AppointmentDetailsDto?> UpdateAppointmentAsync(int idAppointment, UpdateAppointmentRequestDto request);
    
    Task DeleteAppointmentAsync(int idAppointment);
}