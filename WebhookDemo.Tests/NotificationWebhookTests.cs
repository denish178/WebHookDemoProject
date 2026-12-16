using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace WebhookDemo.Tests;

public class NotificationWebhookTests
    : IClassFixture<NotificationApiFactory>
{
    private readonly HttpClient _client;

    public NotificationWebhookTests(NotificationApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PostWebhook_MissingTimestamp_ReturnsUnauthorized()
    {
        // Arrange
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/webhooks/employee");

        request.Headers.Add("X-Webhook-Signature", "sha256=invalid");

        request.Content = new StringContent(
            """{"eventId":"test-1"}""",
            Encoding.UTF8,
            "application/json");

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PostWebhook_MissingSignature_ReturnsUnauthorized()
    {
        // Arrange
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/webhooks/employee");

        request.Headers.Add(
            "X-Webhook-Timestamp",
            timestamp.ToString());

        request.Content = new StringContent(
            """{"eventId":"test-2"}""",
            Encoding.UTF8,
            "application/json");

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
public async Task PostWebhook_InvalidSignature_ReturnsUnauthorized()
{
    // Arrange
    long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    var request = new HttpRequestMessage(
        HttpMethod.Post,
        "/api/webhooks/employee");

    request.Headers.Add(
        "X-Webhook-Timestamp",
        timestamp.ToString());

    request.Headers.Add(
        "X-Webhook-Signature",
        "sha256=invalidsignature");

    request.Content = new StringContent(
        """{"eventId":"test-invalid-signature"}""",
        Encoding.UTF8,
        "application/json");

    // Act
    var response = await _client.SendAsync(request);

    // Assert
    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
}

[Fact]
public async Task PostWebhook_ExpiredTimestamp_ReturnsUnauthorized()
{
    // Arrange
    long expiredTimestamp =
        DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 600;

    using var request = CreateSignedRequest(
        """{"EventId":"test-expired"}""",
        expiredTimestamp);

    // Act
    var response = await _client.SendAsync(request);

    // Assert
    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
}

[Fact]
public async Task PostWebhook_InvalidJson_ReturnsBadRequest()
{
    // Arrange
    using var request = CreateSignedRequest("{ invalid json }");

    // Act
    var response = await _client.SendAsync(request);

    // Assert
    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
}

[Fact]
public async Task PostWebhook_EmptyPayload_ReturnsBadRequest()
{
    // Arrange
    using var request = CreateSignedRequest("");

    // Act
    var response = await _client.SendAsync(request);

    // Assert
    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
}

[Fact]
public async Task PostWebhook_DuplicateEvent_ReturnsConflict()
{
    // Arrange
    string json = """
    {
        "EventId": "duplicate-test-001",
        "EventType": "EmployeeCreated",
        "EmployeeId": 101,
        "EmployeeName": "Rahul Sharma",
        "Department": "IT"
    }
    """;

    // Act
    using var firstRequest = CreateSignedRequest(json);
    var firstResponse = await _client.SendAsync(firstRequest);

    using var secondRequest = CreateSignedRequest(json);
    var secondResponse = await _client.SendAsync(secondRequest);

    // Assert
    Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
    Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
}

[Fact]
public async Task PostWebhook_ValidSignature_ReturnsOk()
{
    // Arrange
    string json = """
    {
        "EventId": "valid-test-001",
        "EventType": "EmployeeCreated",
        "EmployeeId": 102,
        "EmployeeName": "Amit Patel",
        "Department": "HR"
    }
    """;

    using var request = CreateSignedRequest(json);

    // Act
    var response = await _client.SendAsync(request);

    // Assert
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
}

private static HttpRequestMessage CreateSignedRequest(
    string json,
    long? timestamp = null)
{
    timestamp ??= DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    byte[] payload = Encoding.UTF8.GetBytes(json);

    byte[] key = Encoding.UTF8.GetBytes(
        NotificationApiFactory.TestSecret);

    byte[] timestampBytes = Encoding.UTF8.GetBytes(
        timestamp.Value.ToString() + ".");

    byte[] signedData = timestampBytes
        .Concat(payload)
        .ToArray();

    byte[] hash = HMACSHA256.HashData(key, signedData);

    string signature = "sha256=" +
        Convert.ToHexString(hash).ToLowerInvariant();

    var request = new HttpRequestMessage(
        HttpMethod.Post,
        "/api/webhooks/employee");

    request.Headers.Add(
        "X-Webhook-Timestamp",
        timestamp.Value.ToString());

    request.Headers.Add(
        "X-Webhook-Signature",
        signature);

    request.Content = new ByteArrayContent(payload);

    request.Content.Headers.ContentType =
        new MediaTypeHeaderValue("application/json");

    return request;
}
}