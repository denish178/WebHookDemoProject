namespace Notification.API.Models;

public class EmployeeWebhookRequest
{
    public string EventId { get; set; }

    public string EventType { get; set; }

    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; }

    public string Department { get; set; }
}