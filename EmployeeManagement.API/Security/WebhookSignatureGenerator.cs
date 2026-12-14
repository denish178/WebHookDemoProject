using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EmployeeManagement.API.Security;

public static class WebhookSignatureGenerator
{
    public static string GenerateSignature(
        byte[] payload,
        string secret,
        long timestamp)
    {
        byte[] key = Convert.FromBase64String(secret);

        // Create timestamp prefix
        byte[] timestampBytes = Encoding.UTF8.GetBytes(
            timestamp.ToString(CultureInfo.InvariantCulture) + ".");

        // Combine timestamp + payload
        byte[] signedData = new byte[
            timestampBytes.Length + payload.Length];

        Buffer.BlockCopy(
            timestampBytes, 0,
            signedData, 0,
            timestampBytes.Length);

        Buffer.BlockCopy(
            payload, 0,
            signedData, timestampBytes.Length,
            payload.Length);

        // Generate HMAC-SHA256
        byte[] hash = HMACSHA256.HashData(key, signedData);

        return "sha256=" +
            Convert.ToHexString(hash).ToLowerInvariant();
    }
}
