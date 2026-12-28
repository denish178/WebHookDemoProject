using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notification.API.Data;
using Notification.API.Services;
using Webhook.Shared;

namespace Notification.API.Controllers;

[ApiController]
[Route("api/employees")]
[Authorize(Policy = SecurityAudience.Client)]
public sealed class EmployeesController(NotificationDbContext db, ProviderClient provider) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(65536)]
    public async Task<IActionResult> Submit([FromBody] List<EmployeeInput?> employees)
    {
        // Step 1: Postman sends a plain JSON array. Reject the whole batch before dispatch
        // if any employee is invalid; service-to-service encryption happens below.
        if (employees.Count is < 1 or > 100 || employees.Any(e => !ContractJson.ValidEmployee(e)))
            return BadRequest(new { error = "Submit 1–100 employees; each name and department must contain 1–100 characters." });

        // Reserve all correlations before sending ANY request. A fast callback can arrive
        // before the Provider's HTTP acknowledgement is read by this controller.
        var records = employees.Select(e => new EmployeeRequest
        {
            SubmissionId = Guid.NewGuid(), Name = e!.Name, Department = e.Department
        }).ToList();
        db.EmployeeRequests.AddRange(records);
        await db.SaveChangesAsync();

        foreach (var record in records)
        {
            try
            {
                // Continue accepted batch dispatch even if the Postman connection is closed.
                var accepted = await provider.SubmitAsync(new EmployeeSubmission(record.SubmissionId,
                    new EmployeeInput(record.Name, record.Department)), CancellationToken.None);
                // Step 6: Store the Provider GUID and Pending status. The conditional update
                // prevents a late acknowledgement from overwriting an already-final callback.
                await db.EmployeeRequests.Where(r => r.SubmissionId == record.SubmissionId &&
                    (r.RequestId == null || r.RequestId == accepted.RequestId))
                    .ExecuteUpdateAsync(update => update.SetProperty(r => r.RequestId, accepted.RequestId)
                        .SetProperty(r => r.Status, r => r.Status == EmployeeStatus.Submitting
                            ? EmployeeStatus.Pending : r.Status)
                        .SetProperty(r => r.UpdatedAt, DateTime.UtcNow));
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                await db.EmployeeRequests.Where(r => r.SubmissionId == record.SubmissionId &&
                    r.Status == EmployeeStatus.Submitting)
                    .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, EmployeeStatus.SubmissionUnknown)
                        .SetProperty(r => r.Error, "Provider acknowledgement unavailable; a later callback may still complete this request.")
                        .SetProperty(r => r.UpdatedAt, DateTime.UtcNow));
            }
        }
        var ids = records.Select(r => r.SubmissionId).ToList();
        var saved = await db.EmployeeRequests.AsNoTracking().Where(r => ids.Contains(r.SubmissionId)).ToListAsync();
        var allAcknowledged = saved.All(r => r.RequestId.HasValue);
        // A mixed batch is explicit: each record exposes its own transport/business status.
        return StatusCode(allAcknowledged ? 202 : 207, new { requests = saved });
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int skip = 0, [FromQuery] int take = 100)
    {
        if (skip < 0 || take is < 1 or > 100) return BadRequest();
        return Ok(await db.EmployeeRequests.AsNoTracking().OrderByDescending(r => r.CreatedAt)
            .Skip(skip).Take(take).ToListAsync());
    }

    [HttpGet("{requestId:guid}")]
    public async Task<IActionResult> Get(Guid requestId)
    {
        var record = await db.EmployeeRequests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == requestId);
        return record is null ? NotFound() : Ok(record);
    }

    [HttpGet("submissions/{submissionId:guid}")]
    public async Task<IActionResult> GetSubmission(Guid submissionId)
    {
        var record = await db.EmployeeRequests.AsNoTracking().SingleOrDefaultAsync(r => r.SubmissionId == submissionId);
        return record is null ? NotFound() : Ok(record);
    }
}
