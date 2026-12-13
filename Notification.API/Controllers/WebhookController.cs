using Microsoft.AspNetCore.Mvc;
using Notification.API.Models;

namespace Notification.API.Controllers;

[ApiController]
[Route("api/webhooks")]
public class WebhookController : ControllerBase
{
    [HttpPost("employee")]
    public IActionResult ReceiveWebhook(
        [FromBody] EmployeeWebhookRequest request)
    {
        Console.WriteLine("Webhook Received!");
        Console.WriteLine($"Event ID: {request.EventId}");
        Console.WriteLine($"Event Type: {request.EventType}");
        Console.WriteLine($"Employee ID: {request.EmployeeId}");
        Console.WriteLine($"Employee Name: {request.EmployeeName}");
        Console.WriteLine($"Department: {request.Department}");

        return Ok(new
        {
            message = "Webhook received successfully"
        });
    }
}