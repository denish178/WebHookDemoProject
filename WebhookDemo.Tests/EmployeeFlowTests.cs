using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EmployeeManagement.API.Data;
using Microsoft.EntityFrameworkCore;
using Notification.API.Data;
using Webhook.Shared;

namespace WebhookDemo.Tests;

public sealed class EmployeeFlowTests
{
    [Fact]
    public async Task Batch_AcceptsUniqueGuids_ThenPersistsSuccessAndFailureCallbacks()
    {
        using var flow = new TestFlow(delayMilliseconds: 1000);
        var rows = await flow.Submit(new("Amit", "IT"), new("Neha", "HR"), new("Raj", "Rejected"));
        Assert.Equal(3, rows.Select(r => r.RequestId).Distinct().Count());
        Assert.All(rows, r => { Assert.NotNull(r.RequestId); Assert.Equal(EmployeeStatus.Pending, r.Status); });
        var completed = await Task.WhenAll(rows.Select(r => flow.WaitForFinal(r.RequestId!.Value)));
        Assert.Equal(2, completed.Count(r => r.Status == EmployeeStatus.Success));
        Assert.Single(completed, r => r.Status == EmployeeStatus.Failed);
        // Open a fresh context to prove final responses are persisted in the database.
        await using var db = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseSqlite("Data Source=" + flow.ConsumerFile).Options);
        var persisted = await db.EmployeeRequests.AsNoTracking().ToListAsync();
        Assert.Equal(3, persisted.Count);
        Assert.All(persisted, row =>
        {
            var result = JsonSerializer.Deserialize<EmployeeResult>(row.FinalResponseJson!, ContractJson.Options)!;
            Assert.Equal(row.RequestId, result.RequestId);
            Assert.Equal(row.Name, result.Employee.Name);
            Assert.Equal(row.Status, result.Status);
        });
    }

    [Fact]
    public async Task ParallelBatches_KeepEmployeeCorrelationsSeparate()
    {
        using var flow = new TestFlow(delayMilliseconds: 0);
        var batches = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => flow.Submit(new EmployeeInput("Employee " + i, "IT"))));
        var rows = batches.SelectMany(b => b).ToList();
        Assert.Equal(8, rows.Select(r => r.RequestId).Distinct().Count());
        var results = await Task.WhenAll(rows.Select(r => flow.WaitForFinal(r.RequestId!.Value)));
        Assert.Equal(8, results.Select(r => r.Name).Distinct().Count());
        Assert.All(results, r => Assert.Equal(EmployeeStatus.Success, r.Status));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("""[{"name":"","department":"IT"}]""")]
    [InlineData("""[{"name":"Amit"}]""")]
    [InlineData("{broken")]
    public async Task InvalidBatch_DoesNotCreateDatabaseRows(string json)
    {
        using var flow = new TestFlow(worker: false);
        using var response = await flow.Client.PostAsync("/api/employees", new StringContent(json,
            System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty((await flow.Client.GetFromJsonAsync<List<EmployeeRequest>>("/api/employees"))!);
    }

    [Fact]
    public async Task BatchOverLimit_IsRejectedWithoutPartialSubmission()
    {
        using var flow = new TestFlow(worker: false);
        using var response = await flow.Client.PostAsJsonAsync("/api/employees",
            Enumerable.Range(0, 101).Select(i => new EmployeeInput("Amit", "IT")));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ProviderUnavailable_IsVisiblePerEmployee_InsteadOfPretendingAcceptance()
    {
        using var flow = new TestFlow(worker: false) { ProviderUnavailable = true };
        using var response = await flow.Client.PostAsJsonAsync("/api/employees", new[] { new EmployeeInput("Amit", "IT") });
        Assert.Equal((HttpStatusCode)207, response.StatusCode);
        var row = Assert.Single((await response.Content.ReadFromJsonAsync<TestFlow.Batch>())!.Requests);
        Assert.Null(row.RequestId);
        Assert.Equal(EmployeeStatus.SubmissionUnknown, row.Status);
        Assert.NotNull(row.Error);
    }

    [Fact]
    public async Task LostAcknowledgement_LaterCallbackStillCompletesReservedSubmission()
    {
        using var flow = new TestFlow(delayMilliseconds: 300) { LoseAcknowledgement = true };
        using var response = await flow.Client.PostAsJsonAsync("/api/employees", new[] { new EmployeeInput("Amit", "IT") });
        Assert.Equal((HttpStatusCode)207, response.StatusCode);
        var row = Assert.Single((await response.Content.ReadFromJsonAsync<TestFlow.Batch>())!.Requests);
        for (var i = 0; i < 100; i++)
        {
            var saved = await flow.Client.GetFromJsonAsync<EmployeeRequest>("/api/employees/submissions/" + row.SubmissionId);
            if (saved!.Status == EmployeeStatus.Success) { Assert.NotNull(saved.RequestId); return; }
            await Task.Delay(50);
        }
        Assert.Fail("Lost acknowledgement prevented callback correlation.");
    }

    [Fact]
    public async Task CallbackBeforeAcknowledgement_DoesNotRegressFinalStatusToPending()
    {
        using var flow = new TestFlow(worker: false);
        flow.BeforeAcknowledgement = async accepted =>
        {
            using var response = await flow.Callback(new EmployeeResult(accepted.RequestId, accepted.SubmissionId,
                new("Amit", "IT"), EmployeeStatus.Success, "Completed before acknowledgement.", DateTimeOffset.UtcNow));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        };
        var row = Assert.Single(await flow.Submit(new EmployeeInput("Amit", "IT")));
        Assert.Equal(EmployeeStatus.Success, row.Status);
        Assert.NotNull(row.FinalResponseJson);
    }

    [Fact]
    public async Task CallbackFailure_IsRetried_WithoutLosingTheFinalResult()
    {
        using var flow = new TestFlow(delayMilliseconds: 0) { CallbackFailuresRemaining = 1 };
        var row = Assert.Single(await flow.Submit(new EmployeeInput("Amit", "IT")));
        await flow.WaitForFinal(row.RequestId!.Value);
        await using var db = new ProviderDbContext(new DbContextOptionsBuilder<ProviderDbContext>()
            .UseSqlite("Data Source=" + flow.ProviderFile).Options);
        for (var i = 0; i < 50; i++)
        {
            var job = await db.Jobs.AsNoTracking().SingleAsync();
            if (job.Delivered) { Assert.Equal(2, job.CallbackAttempts); Assert.NotNull(job.ResultJson); return; }
            await Task.Delay(25);
        }
        Assert.Fail("Provider did not persist delivery acknowledgement.");
    }

    [Fact]
    public async Task AcceptedJob_SurvivesProviderRestart()
    {
        using var flow = new TestFlow(worker: false, delayMilliseconds: 0);
        var row = Assert.Single(await flow.Submit(new EmployeeInput("Amit", "IT")));
        flow.RestartProvider(worker: true);
        var result = await flow.WaitForFinal(row.RequestId!.Value);
        Assert.Equal(EmployeeStatus.Success, result.Status);
    }

    [Fact]
    public async Task RetriedSubmission_ReturnsOriginalGuid_AndRejectsChangedEmployee()
    {
        using var flow = new TestFlow(worker: false);
        var payload = new EmployeeSubmission(Guid.NewGuid(), new("Amit", "IT"));
        using var first = flow.Security.CreateRequest("/api/employees", payload, SecurityAudience.Provider);
        using var firstResponse = await flow.ProviderHttp.SendAsync(first);
        var accepted = await firstResponse.Content.ReadFromJsonAsync<AcceptedEmployee>();
        using var retry = flow.Security.CreateRequest("/api/employees", payload, SecurityAudience.Provider);
        using var retryResponse = await flow.ProviderHttp.SendAsync(retry);
        Assert.Equal(HttpStatusCode.Accepted, retryResponse.StatusCode);
        Assert.Equal(accepted, await retryResponse.Content.ReadFromJsonAsync<AcceptedEmployee>());
        using var changed = flow.Security.CreateRequest("/api/employees", payload with { Employee = new("Other", "IT") }, SecurityAudience.Provider);
        using var changedResponse = await flow.ProviderHttp.SendAsync(changed);
        Assert.Equal(HttpStatusCode.Conflict, changedResponse.StatusCode);
    }
}
