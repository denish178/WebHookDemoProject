using EmployeeManagement.API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Webhook.Shared;

namespace EmployeeManagement.API.Controllers;

[ApiController]
[Route("api/employees")]
[Authorize(Policy = SecurityAudience.Provider)]
public sealed class EmployeeController(ProviderDbContext db, SecurePayload security) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateEmployee(CancellationToken ct)
    {
        // Steps 3–4: JWT middleware runs first; verify HMAC, decrypt, then validate JSON.
        var submission = await security.ReadAsync<EmployeeSubmission>(Request, SecurityAudience.Provider, ct);
        if (submission.SubmissionId == Guid.Empty || !ContractJson.ValidEmployee(submission.Employee))
            return BadRequest(new { error = "A submissionId and valid employee name/department are required." });

        var existing = await db.Jobs.SingleOrDefaultAsync(j => j.SubmissionId == submission.SubmissionId, ct);
        if (existing is not null) return AcceptedOrConflict(existing, submission);
        var job = new ProviderJob
        {
            RequestId = Guid.NewGuid(), SubmissionId = submission.SubmissionId,
            Name = submission.Employee.Name, Department = submission.Employee.Department
        };
        db.Jobs.Add(job);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            // Concurrent retries of one submission must resolve to the same durable GUID.
            db.ChangeTracker.Clear();
            existing = await db.Jobs.SingleOrDefaultAsync(j => j.SubmissionId == submission.SubmissionId, ct);
            if (existing is null) throw;
            return AcceptedOrConflict(existing, submission);
        }
        // Step 5: Return HTTP 202 with a unique GUID after durable acceptance.
        // Processing and callback delivery happen independently in the hosted worker.
        return AcceptedAtAction(nameof(GetRequest), new { requestId = job.RequestId },
            new AcceptedEmployee(job.RequestId, job.SubmissionId));
    }

    private IActionResult AcceptedOrConflict(ProviderJob job, EmployeeSubmission submission) =>
        job.Name != submission.Employee.Name || job.Department != submission.Employee.Department
            ? Conflict(new { error = "submissionId already belongs to a different employee payload." })
            : AcceptedAtAction(nameof(GetRequest), new { requestId = job.RequestId },
                new AcceptedEmployee(job.RequestId, job.SubmissionId));

    [HttpGet("requests/{requestId:guid}")]
    public async Task<IActionResult> GetRequest(Guid requestId, CancellationToken ct)
    {
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.RequestId == requestId, ct);
        return job is null ? NotFound() : Ok(new
        {
            job.RequestId, job.SubmissionId, job.Delivered, job.CallbackAttempts,
            job.LastDeliveryError, job.NextAttemptAt,
            processingStatus = job.ResultJson is null ? "Pending" : "Processed"
        });
    }
}
