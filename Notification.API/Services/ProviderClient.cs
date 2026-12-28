using System.Net;
using System.Net.Http.Json;
using Webhook.Shared;

namespace Notification.API.Services;

public sealed class ProviderClient(HttpClient client, SecurePayload security)
{
    public async Task<AcceptedEmployee> SubmitAsync(EmployeeSubmission submission, CancellationToken ct)
    {
        // Step 2: CreateRequest serializes JSON, encrypts it, signs the encrypted bytes,
        // and attaches a short-lived JWT scoped to the Provider audience.
        using var request = security.CreateRequest("api/employees", submission, SecurityAudience.Provider);
        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.Accepted)
            throw new HttpRequestException("Provider did not acknowledge the submission with HTTP 202.");
        var accepted = await response.Content.ReadFromJsonAsync<AcceptedEmployee>(ContractJson.Options, ct);
        if (accepted is null || accepted.RequestId == Guid.Empty || accepted.SubmissionId != submission.SubmissionId)
            throw new HttpRequestException("Provider returned an invalid acknowledgement.");
        return accepted;
    }
}
