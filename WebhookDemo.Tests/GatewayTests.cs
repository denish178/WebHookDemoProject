using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Notification.API.Data;
using Webhook.Shared;

namespace WebhookDemo.Tests;

public sealed class GatewayTests
{
    [Fact]
    public async Task Gateway_RoutesTheEntireBatchSubmissionAndCallbackFlow()
    {
        using var flow = new TestFlow(gateway: true, delayMilliseconds: 300);
        var client = flow.GatewayHttp!;
        using var response = await client.PostAsJsonAsync("/consumer/api/employees", new[]
        {
            new EmployeeInput("Amit", "IT"), new("Neha", "HR"), new("Raj", "Rejected")
        });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var rows = (await response.Content.ReadFromJsonAsync<TestFlow.Batch>())!.Requests;
        Assert.Equal(3, rows.Select(r => r.RequestId).Distinct().Count());

        foreach (var row in rows)
        {
            var saved = await WaitForFinal(client, row.RequestId!.Value);
            Assert.Equal(row.Department == "Rejected" ? EmployeeStatus.Failed : EmployeeStatus.Success, saved.Status);
            var result = JsonSerializer.Deserialize<EmployeeResult>(saved.FinalResponseJson!, ContractJson.Options)!;
            Assert.Equal(row.RequestId, result.RequestId);
            Assert.Equal(row.SubmissionId, result.SubmissionId);
            Assert.Equal(row.Name, result.Employee.Name);
        }
        // Successful service validation proves Ocelot preserved JWT/HMAC headers and
        // encrypted bytes on both the Provider submission and Consumer callback hops.
        Assert.Equal(3, flow.GatewayDownstreamPaths.Count(path => path == "/api/webhooks/employee"));

        using var providerStatus = new HttpRequestMessage(HttpMethod.Get,
            "/provider/api/employees/requests/" + rows[0].RequestId);
        providerStatus.Headers.Authorization = new("Bearer", flow.Security.CreateToken(SecurityAudience.Provider));
        using var providerResponse = await client.SendAsync(providerStatus);
        Assert.Equal(HttpStatusCode.OK, providerResponse.StatusCode);
    }

    [Fact]
    public async Task Gateway_ProviderAcceptanceLocationPointsToTheGatewayStatusRoute()
    {
        using var flow = new TestFlow(gateway: true, worker: false);
        using var request = flow.Security.CreateRequest("/provider/api/employees",
            new EmployeeSubmission(Guid.NewGuid(), new("Amit", "IT")), SecurityAudience.Provider);
        using var response = await flow.GatewayHttp!.SendAsync(request);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var accepted = (await response.Content.ReadFromJsonAsync<AcceptedEmployee>())!;
        Assert.NotNull(response.Headers.Location);
        Assert.Equal("/provider/api/employees/requests/" + accepted.RequestId,
            response.Headers.Location.AbsolutePath);
        using var statusRequest = new HttpRequestMessage(HttpMethod.Get, response.Headers.Location);
        statusRequest.Headers.Authorization = new("Bearer", flow.Security.CreateToken(SecurityAudience.Provider));
        using var statusResponse = await flow.GatewayHttp.SendAsync(statusRequest);
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
    }

    [Fact]
    public async Task Gateway_PreservesPaginationQueryAndSubmissionLookup()
    {
        using var flow = new TestFlow(gateway: true, worker: false);
        var rows = await flow.Submit(new("Amit", "IT"), new("Neha", "HR"));
        var client = flow.GatewayHttp!;
        var page = await client.GetFromJsonAsync<List<EmployeeRequest>>("/consumer/api/employees?skip=1&take=1");
        Assert.Single(page!);
        var saved = await client.GetFromJsonAsync<EmployeeRequest>(
            "/consumer/api/employees/submissions/" + rows[0].SubmissionId);
        Assert.Equal(rows[0].RequestId, saved!.RequestId);
    }

    [Theory]
    [InlineData("/consumer/api/employees", "GET", null, 401)]
    [InlineData("/provider/api/employees", "POST", null, 401)]
    [InlineData("/consumer/api/webhooks/employee", "POST", null, 401)]
    [InlineData("/consumer/api/employees", "GET", SecurityAudience.Provider, 403)]
    [InlineData("/provider/api/employees", "POST", SecurityAudience.Client, 403)]
    [InlineData("/consumer/api/webhooks/employee", "POST", SecurityAudience.Client, 403)]
    public async Task Gateway_RejectsUnauthenticatedOrWrongAudienceBeforeForwarding(
        string path, string method, string? audience, int status)
    {
        using var flow = new TestFlow(gateway: true, worker: false);
        flow.GatewayHttp!.DefaultRequestHeaders.Authorization = null;
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (audience is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", flow.Security.CreateToken(audience));
        using var response = await flow.GatewayHttp.SendAsync(request);
        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        Assert.Empty(flow.GatewayDownstreamPaths);
    }

    [Theory]
    [InlineData(SecurityAudience.Provider, "/provider/api/employees")]
    [InlineData(SecurityAudience.Callback, "/consumer/api/webhooks/employee")]
    public async Task Gateway_PreservesDownstreamSignatureValidation(string audience, string path)
    {
        using var flow = new TestFlow(gateway: true, worker: false);
        using var request = flow.Security.CreateRequest(path, new { }, audience);
        request.Headers.Remove(SecurePayload.SignatureHeader);
        using var response = await flow.GatewayHttp!.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(flow.GatewayDownstreamPaths);
    }

    [Fact]
    public async Task Gateway_ReturnsBadGatewayWhenProviderCannotBeReached()
    {
        using var flow = new TestFlow(gateway: true, worker: false) { GatewayProviderUnavailable = true };
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "/provider/api/employees/requests/" + Guid.NewGuid());
        request.Headers.Authorization = new("Bearer", flow.Security.CreateToken(SecurityAudience.Provider));
        using var response = await flow.GatewayHttp!.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Theory]
    [InlineData("/unmapped")]
    [InlineData("/consumer/api/unknown")]
    public async Task Gateway_DoesNotExposeUnconfiguredRoutes(string path)
    {
        using var flow = new TestFlow(gateway: true, worker: false);
        using var response = await flow.GatewayHttp!.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(flow.GatewayDownstreamPaths);
    }

    private static async Task<EmployeeRequest> WaitForFinal(HttpClient client, Guid requestId)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var row = await client.GetFromJsonAsync<EmployeeRequest>("/consumer/api/employees/" + requestId);
            if (row!.Status is EmployeeStatus.Success or EmployeeStatus.Failed) return row;
            await Task.Delay(50);
        }
        throw new TimeoutException("Callback did not complete through the Gateway.");
    }
}
