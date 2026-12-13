using System.Security.Cryptography;

namespace EmployeeManagement.API.Security;

public static class WebhookSignatureGenerator
{
    public static string GenerateSignature(
        byte[] payload,
        string secret)
    {
        byte[] key = Convert.FromBase64String(secret);

        byte[] hash = HMACSHA256.HashData(key, payload);

        return "sha256=" + Convert.ToHexString(hash)
            .ToLowerInvariant();
    }
}
