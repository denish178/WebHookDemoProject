using System.Text.Json;
using EmployeeManagement.API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Webhook.Shared;

namespace EmployeeManagement.API.Services;

public sealed class ProcessingOptions
{
    public int DelayMilliseconds { get; set; } = 2000;
    public string CallbackUrl { get; set; } = "http://localhost:7000/consumer/api/webhooks/employee";
    public string RejectedDepartment { get; set; } = "Rejected";
}

// One worker owns this demo's durable SQLite queue. Do not run multiple Provider replicas
// against the same database without adding a database claim/lease or a message broker.
public sealed class EmployeeProcessingWorker(IServiceScopeFactory scopes, IHttpClientFactory clients,
    SecurePayload security, IOptions<ProcessingOptions> options,
    ILogger<EmployeeProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ProviderDbContext>();
                var now = DateTime.UtcNow;
                var job = await db.Jobs.Where(j => !j.Delivered && j.NextAttemptAt <= now)
                    .OrderBy(j => j.NextAttemptAt).FirstOrDefaultAsync(stoppingToken);
                if (job is null)
                {
                    await Task.Delay(1000, stoppingToken);
                    continue;
                }
                if (job.ResultJson is null)
                {
                    // Step 7: Simulate work outside the original Provider HTTP request.
                    await Task.Delay(options.Value.DelayMilliseconds, stoppingToken);
                    var rejected = string.Equals(job.Department, options.Value.RejectedDepartment,
                        StringComparison.OrdinalIgnoreCase);
                    var result = new EmployeeResult(job.RequestId, job.SubmissionId,
                        new EmployeeInput(job.Name, job.Department),
                        rejected ? EmployeeStatus.Failed : EmployeeStatus.Success,
                        rejected ? "Employee rejected by the simulated business rule." : "Employee processed successfully.",
                        DateTimeOffset.UtcNow);
                    job.ResultJson = JsonSerializer.Serialize(result, ContractJson.Options);
                    // Step 8: Persist the final JSON BEFORE sending so retries preserve the result.
                    await db.SaveChangesAsync(stoppingToken);
                }
                job.CallbackAttempts++;
                try
                {
                    var result = JsonSerializer.Deserialize<EmployeeResult>(job.ResultJson, ContractJson.Options)!;
                    // Steps 8–9: Encrypt and sign the result, attach a callback JWT, then POST it.
                    using var request = security.CreateRequest(options.Value.CallbackUrl, result, SecurityAudience.Callback);
                    using var response = await clients.CreateClient("callback").SendAsync(request, stoppingToken);
                    response.EnsureSuccessStatusCode();
                    job.Delivered = true;
                    job.LastDeliveryError = null;
                }
                catch (Exception ex) when (ex is HttpRequestException ||
                    ex is OperationCanceledException && !stoppingToken.IsCancellationRequested)
                {
                    job.LastDeliveryError = ex is OperationCanceledException ? "Callback timeout." : "Callback HTTP/network failure.";
                    job.NextAttemptAt = DateTime.UtcNow.AddSeconds(Math.Min(60, Math.Pow(2, Math.Min(job.CallbackAttempts, 6))));
                    logger.LogWarning("Callback for {RequestId} failed on attempt {Attempt}; retry scheduled.",
                        job.RequestId, job.CallbackAttempts);
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Employee worker iteration failed; durable work will be retried.");
                try { await Task.Delay(1000, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            }
        }
    }
}
