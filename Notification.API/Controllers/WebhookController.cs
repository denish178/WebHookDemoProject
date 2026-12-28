using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notification.API.Data;
using Webhook.Shared;

namespace Notification.API.Controllers;

[ApiController]
[Route("api/webhooks")]
[Authorize(Policy = SecurityAudience.Callback)]
public sealed class WebhookController(NotificationDbContext db, SecurePayload security) : ControllerBase
{
    [HttpPost("employee")]
    public async Task<IActionResult> ReceiveWebhook(CancellationToken ct)
    {
        // Step 10: JWT authorization has succeeded. Verify HMAC, decrypt and validate JSON.
        var result = await security.ReadAsync<EmployeeResult>(Request, SecurityAudience.Callback, ct);
        if (!ContractJson.ValidResult(result)) return BadRequest(new { error = "Invalid final response schema." });
        var record = await db.EmployeeRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.SubmissionId == result.SubmissionId, ct);
        if (record is null) return NotFound(new { error = "Unknown submissionId." });
        // Step 11: Check the Provider GUID and original employee before modifying the database.
        if ((record.RequestId.HasValue && record.RequestId != result.RequestId) ||
            record.Name != result.Employee.Name || record.Department != result.Employee.Department)
            return Conflict(new { error = "Callback GUID or employee does not match the original submission." });

        var json = JsonSerializer.Serialize(result, ContractJson.Options);
        // Step 12: Persist the final JSON and Success/Failed in one atomic transition.
        // This protects against concurrent, duplicate and contradictory callbacks.
        var updated = await db.EmployeeRequests.Where(r => r.SubmissionId == result.SubmissionId &&
            (r.RequestId == null || r.RequestId == result.RequestId) &&
            (r.Status == EmployeeStatus.Submitting || r.Status == EmployeeStatus.Pending ||
             r.Status == EmployeeStatus.SubmissionUnknown))
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.RequestId, result.RequestId)
                .SetProperty(r => r.Status, result.Status)
                .SetProperty(r => r.FinalResponseJson, json)
                .SetProperty(r => r.Error, (string?)null)
                .SetProperty(r => r.UpdatedAt, DateTime.UtcNow), ct);
        if (updated == 1) return Ok(new { result.RequestId, result.Status });
        record = await db.EmployeeRequests.AsNoTracking()
            .SingleAsync(r => r.SubmissionId == result.SubmissionId, ct);
        // Return 200 for an identical redelivery so the Provider can stop retrying safely.
        return record.FinalResponseJson == json
            ? Ok(new { result.RequestId, result.Status, duplicate = true })
            : Conflict(new { error = "A different final result has already been recorded." });
    }
}
