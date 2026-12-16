using System.Net.Http.Headers;
using System.Text.Json;
using EmployeeManagement.API.Models;
using EmployeeManagement.API.Security;

namespace EmployeeManagement.API.Services;

public class WebhookService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public WebhookService(
        HttpClient httpClient,
        IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task SendEmployeeCreatedEvent(Employee employee)
    {
        // 1. Get shared secret
        var secret = _configuration["Webhook:Secret"]
            ?? throw new InvalidOperationException(
                "Webhook secret is not configured.");

        // 2. Create webhook payload
        var payload = new
        {
            EventId = Guid.NewGuid().ToString(),
            EventType = "EmployeeCreated",
            EmployeeId = employee.Id,
            EmployeeName = employee.Name,
            Department = employee.Department
        };

        // 3. Serialize payload
        byte[] payloadBytes =
            JsonSerializer.SerializeToUtf8Bytes(payload);

        // 4. Generate Unix timestamp (seconds)
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // 5. Generate timestamp-based HMAC signature
        string signature =
            WebhookSignatureGenerator.GenerateSignature(
                payloadBytes, secret, timestamp);

        // 6. Create HTTP request
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "api/webhooks/employee");

        request.Content = new ByteArrayContent(payloadBytes);

        request.Content.Headers.ContentType =
            new MediaTypeHeaderValue("application/json");

        // 7. Add security headers
        request.Headers.Add(
            "X-Webhook-Timestamp",
            timestamp.ToString());

        request.Headers.Add(
            "X-Webhook-Signature",
            signature);

                // 8. Send request
        try
        {
            using var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = await response.Content.ReadAsStringAsync();

                throw new HttpRequestException(
                    $"Webhook failed. Status: {(int)response.StatusCode}, Response: {errorMessage}");
            }
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Webhook network/HTTP error: {ex.Message}");
            throw;
        }
        catch (TaskCanceledException ex)
        {
            Console.WriteLine($"Webhook request timed out: {ex.Message}");
            throw;
        }
    }
}