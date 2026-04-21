using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using APBD_PJATK_Cw6_s32529.DTOs;
using APBD_PJATK_Cw6_s32529.Services;

namespace APBD_PJATK_Cw6_s32529.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentsController : ControllerBase
{
    private readonly IAppointmentService _appointmentService;
    
    public AppointmentsController(IAppointmentService appointmentService)
    {
        _appointmentService = appointmentService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAppointments(
        [FromQuery] [RegularExpression("^(Scheduled|Completed|Cancelled)$", ErrorMessage = "Nieprawidłowy status.")] string? status,
        [FromQuery] string? patientLastName)
    {
        var appointments = await _appointmentService.GetAppointmentsAsync(status, patientLastName);
        return Ok(appointments);
    }
}