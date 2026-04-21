using APBD_PJATK_Cw6_s32529.DTOs;

namespace APBD_PJATK_Cw6_s32529.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName);
}