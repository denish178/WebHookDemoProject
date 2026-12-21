using System.Text.Json;
using System.Text.Json.Serialization;

namespace Webhook.Shared;

public sealed record EmployeeInput(string Name, string Department);

public sealed record EmployeeSubmission(Guid SubmissionId, EmployeeInput Employee);
public sealed record AcceptedEmployee(Guid RequestId, Guid SubmissionId);
public sealed record EmployeeResult(Guid RequestId, Guid SubmissionId, EmployeeInput Employee,
    string Status, string Message, DateTimeOffset ProcessedAt);

public static class EmployeeStatus
{
    public const string Submitting = "Submitting";
    public const string Pending = "Pending";
    public const string Success = "Success";
    public const string Failed = "Failed";
    // A transport timeout does not prove that the Provider rejected the employee.
    public const string SubmissionUnknown = "SubmissionUnknown";
}

public static class ContractJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static bool ValidEmployee(EmployeeInput? employee) => employee is not null &&
        !string.IsNullOrWhiteSpace(employee.Name) && employee.Name.Length <= 100 &&
        !string.IsNullOrWhiteSpace(employee.Department) && employee.Department.Length <= 100;

    public static bool ValidResult(EmployeeResult result) =>
        result.RequestId != Guid.Empty && result.SubmissionId != Guid.Empty &&
        ValidEmployee(result.Employee) &&
        result.Status is EmployeeStatus.Success or EmployeeStatus.Failed &&
        !string.IsNullOrWhiteSpace(result.Message) && result.Message.Length <= 500 &&
        result.ProcessedAt != default;
}
