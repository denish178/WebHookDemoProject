using System.Net;
using System.Net.Http.Json;
using Notification.API.Data;
using Webhook.Shared;

namespace WebhookDemo.Tests;

public sealed class CallbackTests
{
    private static EmployeeRequest Pending() => new()
    {
        SubmissionId = Guid.NewGuid(), RequestId = Guid.NewGuid(), Name = "Amit", Department = "IT",
        Status = EmployeeStatus.Pending
    };

    private static EmployeeResult Result(EmployeeRequest row) => new(row.RequestId!.Value,
        row.SubmissionId, new(row.Name, row.Department), EmployeeStatus.Success, "Processed.", DateTimeOffset.UtcNow);

    [Fact]
    public async Task DuplicateCallback_IsIdempotent_AndContradictoryResultIsRejected()
    {
        using var flow = new TestFlow(worker: false);
        var row = Pending();
        await flow.Seed(row);
        var result = Result(row);
        using var first = await flow.Callback(result);
        using var duplicate = await flow.Callback(result);
        using var conflicting = await flow.Callback(result with { Status = EmployeeStatus.Failed });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflicting.StatusCode);
        var saved = await flow.Client.GetFromJsonAsync<EmployeeRequest>("/api/employees/" + row.RequestId);
        Assert.Equal(EmployeeStatus.Success, saved!.Status);
    }

    [Theory]
    [InlineData("unknown", 404)]
    [InlineData("wrong-guid", 409)]
    [InlineData("wrong-employee", 409)]
    [InlineData("empty-guid", 400)]
    [InlineData("invalid-status", 400)]
    [InlineData("missing-employee", 400)]
    public async Task InvalidCorrelationOrResult_DoesNotChangePendingRecord(string scenario, int status)
    {
        using var flow = new TestFlow(worker: false);
        var row = Pending();
        await flow.Seed(row);
        var result = Result(row);
        result = scenario switch
        {
            "unknown" => result with { SubmissionId = Guid.NewGuid() },
            "wrong-guid" => result with { RequestId = Guid.NewGuid() },
            "wrong-employee" => result with { Employee = new("Someone else", "IT") },
            "empty-guid" => result with { RequestId = Guid.Empty },
            "invalid-status" => result with { Status = "Pending" },
            "missing-employee" => result with { Employee = null! },
            _ => result
        };
        using var response = await flow.Callback(result);
        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        var saved = await flow.Client.GetFromJsonAsync<EmployeeRequest>("/api/employees/" + row.RequestId);
        Assert.Equal(EmployeeStatus.Pending, saved!.Status);
        Assert.Null(saved.FinalResponseJson);
    }

    [Fact]
    public async Task ConcurrentContradictoryCallbacks_AllowExactlyOneFinalTransition()
    {
        using var flow = new TestFlow(worker: false);
        var row = Pending();
        await flow.Seed(row);
        var result = Result(row);
        var responses = await Task.WhenAll(flow.Callback(result), flow.Callback(result with { Status = EmployeeStatus.Failed }));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }
}
