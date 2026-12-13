using EmployeeManagement.API.Models;
using System.Net.Http.Json;

namespace EmployeeManagement.API.Services;

public class WebhookService
{
    private readonly HttpClient _httpClient;

    public WebhookService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task SendEmployeeCreatedEvent(Employee employee)
    {
        var payload = new
        {
            EventId = Guid.NewGuid().ToString(),
            EventType = "EmployeeCreated",
            EmployeeId = employee.Id,
            EmployeeName = employee.Name,
            Department = employee.Department
        };

        var response = await _httpClient.PostAsJsonAsync(
            "api/webhooks/employee",
            payload
        );

        response.EnsureSuccessStatusCode();
    }
}