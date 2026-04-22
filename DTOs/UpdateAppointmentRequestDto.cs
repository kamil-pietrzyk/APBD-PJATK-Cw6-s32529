using System.ComponentModel.DataAnnotations;

namespace APBD_PJATK_Cw6_s32529.DTOs;

public class UpdateAppointmentRequestDto
{
    public int IdPatient { get; set; }
    public int IdDoctor { get; set; }
    public DateTime AppointmentDate { get; set; }
    [RegularExpression("^(Scheduled|Completed|Cancelled)$", ErrorMessage = "Dozwolone statusy to: Scheduled, Completed, Cancelled.")]
    public string Status { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string? InternalNotes { get; set; }
}