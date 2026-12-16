using Microsoft.AspNetCore.Mvc;
using EmployeeManagement.API.Models;
using EmployeeManagement.API.Services;

namespace EmployeeManagement.API.Controllers;

[ApiController]
[Route("api/employees")]
public class EmployeeController : ControllerBase
{
    private readonly WebhookService _webhookService;

    public EmployeeController(WebhookService webhookService)
    {
        _webhookService = webhookService;
    }

    [HttpPost]
public async Task<IActionResult> CreateEmployee(Employee employee)
{
    employee.Id = 1;

    try
    {
        await _webhookService.SendEmployeeCreatedEvent(employee);

        return Ok(new
        {
            message = "Employee created and webhook sent",
            employee
        });
    }
    catch (HttpRequestException)
    {
        return StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            new
            {
                message = "Employee webhook delivery failed. Notification service is unavailable."
            });
    }
    catch (TaskCanceledException)
    {
        return StatusCode(
            StatusCodes.Status504GatewayTimeout,
            new
            {
                message = "Employee webhook request timed out."
            });
    }
}
}