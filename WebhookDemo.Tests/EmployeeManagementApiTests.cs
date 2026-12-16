
using System.Net;
using System.Net.Http.Json;
using RichardSzalay.MockHttp;
using Xunit;

namespace WebhookDemo.Tests;

public class EmployeeManagementApiTests
{
    private const string WebhookUrl =
        "http://localhost:5123/api/webhooks/employee";

    [Fact]
    public async Task CreateEmployee_ValidRequest_ReturnsOk()
    {
        using var factory = new EmployeeManagementApiFactory();

        factory.MockHandler
            .When(HttpMethod.Post, WebhookUrl)
            .Respond(HttpStatusCode.OK);

        using var client = factory.CreateClient();

        var employee = new
        {
            Name = "Rahul Sharma",
            Department = "IT"
        };

        var response = await client.PostAsJsonAsync(
            "/api/employees", employee);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string responseBody =
            await response.Content.ReadAsStringAsync();

        Assert.Contains(
            "Employee created and webhook sent", responseBody);

        Assert.Contains("Rahul Sharma", responseBody);
    }

    [Fact]
    public async Task CreateEmployee_WebhookDeliveryFails_Returns503()
    {
        using var factory = new EmployeeManagementApiFactory();

        factory.MockHandler
            .When(HttpMethod.Post, WebhookUrl)
            .Respond(
                HttpStatusCode.InternalServerError,
                "application/json",
                """{"message":"Server error"}""");

        using var client = factory.CreateClient();

        var employee = new
        {
            Name = "Rahul Sharma",
            Department = "IT"
        };

        var response = await client.PostAsJsonAsync(
            "/api/employees", employee);

        Assert.Equal(
            HttpStatusCode.ServiceUnavailable,
            response.StatusCode);
    }

   
[Fact]
public async Task CreateEmployee_WebhookTimesOut_Returns504()
{
    using var factory =
        new EmployeeManagementApiFactory(simulateTimeout: true);

    using var client = factory.CreateClient();

    var employee = new
    {
        Name = "Amit Patel",
        Department = "HR"
    };

    var response = await client.PostAsJsonAsync(
        "/api/employees", employee);

    Assert.Equal(
        HttpStatusCode.GatewayTimeout,
        response.StatusCode);
}

    
[Fact]
public async Task CreateEmployee_WebhookReceivesSignedRequest()
{
    using var factory = new EmployeeManagementApiFactory();

    factory.MockHandler
        .When(HttpMethod.Post, WebhookUrl)
        .With(request =>
            request.Headers.Contains("X-Webhook-Timestamp") &&
            request.Headers.Contains("X-Webhook-Signature") &&
            request.Headers.GetValues("X-Webhook-Signature")
                .First().StartsWith("sha256="))
        .Respond(HttpStatusCode.OK);

    using var client = factory.CreateClient();

    var employee = new
    {
        Name = "Amit Patel",
        Department = "HR"
    };

    var response = await client.PostAsJsonAsync(
        "/api/employees", employee);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
}

}
