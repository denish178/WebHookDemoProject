using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Notification.API.Models;
using Notification.API.Services;

namespace Notification.API.Controllers;

[ApiController]
[Route("api/webhooks")]
public class WebhookController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly ProcessedEventStore _processedEventStore;

    public WebhookController(
    IConfiguration configuration,
    ProcessedEventStore processedEventStore)
    {
    _configuration = configuration;
    _processedEventStore = processedEventStore;
    }

    [HttpPost("employee")]
    public async Task<IActionResult> ReceiveWebhook()
    {
        // 1. Read timestamp header
        if (!Request.Headers.TryGetValue(
            "X-Webhook-Timestamp", out var timestampHeader))
        {
            return Unauthorized("Missing webhook timestamp.");
        }

        // 2. Read signature header
        if (!Request.Headers.TryGetValue(
            "X-Webhook-Signature", out var signatureHeader))
        {
            return Unauthorized("Missing webhook signature.");
        }

        // 3. Parse timestamp
        if (!long.TryParse(
            timestampHeader.ToString(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out long timestamp))
        {
            return Unauthorized("Invalid webhook timestamp.");
        }

        // 4. Validate timestamp (5-minute window)
        long currentTimestamp =
            DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        const long toleranceSeconds = 300;

        if (Math.Abs((decimal)currentTimestamp - timestamp)
            > toleranceSeconds)
        {
            return Unauthorized("Webhook timestamp expired.");
        }

        // 5. Get shared secret
        var secret = _configuration["Webhook:Secret"];

        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException(
                "Webhook secret is not configured.");
        }

        // Validate empty request body
        if(Request.ContentLength == 0){
            return BadRequest("Webhook payload cannot be empty.");
        }

        // 6. Read exact raw request body
        using var memoryStream = new MemoryStream();
        await Request.Body.CopyToAsync(memoryStream);

        byte[] payloadBytes = memoryStream.ToArray();

        // 7. Recreate signed data: timestamp + "." + payload
        byte[] timestampBytes = Encoding.UTF8.GetBytes(
            timestamp.ToString(CultureInfo.InvariantCulture) + ".");

        byte[] signedData = new byte[
            timestampBytes.Length + payloadBytes.Length];

        Buffer.BlockCopy(
            timestampBytes, 0,
            signedData, 0,
            timestampBytes.Length);

        Buffer.BlockCopy(
            payloadBytes, 0,
            signedData, timestampBytes.Length,
            payloadBytes.Length);

        // 8. Generate expected HMAC
        byte[] key;

        try
        {
            key = Convert.FromBase64String(secret);
        }
        catch (FormatException)
        {
        return StatusCode(
            StatusCodes.Status500InternalServerError,
            "Webhook secret configuration is invalid.");
        }

        byte[] expectedHash =
            HMACSHA256.HashData(key, signedData);

        string expectedSignature =
            "sha256=" + Convert.ToHexString(expectedHash)
                .ToLowerInvariant();

        // 9. Compare signatures securely
        bool isValid = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedSignature),
            Encoding.UTF8.GetBytes(signatureHeader.ToString()));

        if (!isValid)
        {
            return Unauthorized("Invalid webhook signature.");
        }

        // 10. Deserialize verified payload
EmployeeWebhookRequest? webhookRequest;

try
{
    webhookRequest = JsonSerializer.Deserialize<EmployeeWebhookRequest>(
        payloadBytes,
        new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
}
catch (JsonException)
{
    return BadRequest("Invalid webhook JSON payload.");
}

if (webhookRequest is null)
{
    return BadRequest("Invalid webhook payload.");
}

// 11. Validate Event ID
if (string.IsNullOrWhiteSpace(webhookRequest.EventId))
{
    return BadRequest("Event ID is required.");
}

// 12. Check for duplicate event
bool isNewEvent = _processedEventStore.TryMarkAsProcessed(
    webhookRequest.EventId);

if (!isNewEvent)
{
    return Conflict("Duplicate webhook event detected.");
}

Console.WriteLine("Verified Webhook Received!");
Console.WriteLine($"Event ID: {webhookRequest.EventId}");
Console.WriteLine($"Event Type: {webhookRequest.EventType}");
Console.WriteLine($"Employee: {webhookRequest.EmployeeName}");

return Ok(new
{
    message = "Webhook signature and timestamp verified."
});
}
}