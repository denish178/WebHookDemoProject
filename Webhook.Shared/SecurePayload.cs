using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Webhook.Shared;

public sealed record EncryptedEnvelope(string Nonce, string Ciphertext, string Tag);
public sealed class SecurePayloadException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed class SecurePayload(IOptions<SecurityOptions> options)
{
    private readonly SecurityOptions settings = options.Value;
    public const string TimestampHeader = "X-Webhook-Timestamp";
    public const string SignatureHeader = "X-Webhook-Signature";

    public string CreateToken(string audience, DateTime? expires = null)
    {
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(settings.Issuer, audience,
            [new Claim(JwtRegisteredClaimNames.Sub, audience),
             new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
            now.AddSeconds(-1), expires ?? now.AddMinutes(15),
            new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(settings.JwtKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public byte[] Encrypt<T>(T value)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(value, ContractJson.Options);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        // Use the platform AES-GCM implementation with a fresh nonce for every delivery.
        using var aes = new AesGcm(Convert.FromBase64String(settings.EncryptionKey), tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        return JsonSerializer.SerializeToUtf8Bytes(new EncryptedEnvelope(
            Convert.ToBase64String(nonce), Convert.ToBase64String(ciphertext),
            Convert.ToBase64String(tag)), ContractJson.Options);
    }

    public T Decrypt<T>(byte[] body)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<EncryptedEnvelope>(body, ContractJson.Options)
                ?? throw new JsonException();
            var nonce = Convert.FromBase64String(envelope.Nonce);
            var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            var tag = Convert.FromBase64String(envelope.Tag);
            if (nonce.Length != 12 || tag.Length != 16) throw new JsonException();
            var plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(Convert.FromBase64String(settings.EncryptionKey), 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return JsonSerializer.Deserialize<T>(plaintext, ContractJson.Options)
                ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is JsonException or FormatException or
            CryptographicException or ArgumentException)
        {
            throw new SecurePayloadException(400, "Invalid encrypted payload or JSON schema.");
        }
    }

    public string Sign(byte[] body, long timestamp, string audience)
    {
        // Bind the signature to the delivery direction and the EXACT encrypted HTTP bytes.
        var prefix = Encoding.UTF8.GetBytes(
            timestamp.ToString(CultureInfo.InvariantCulture) + "." + audience + ".");
        var data = new byte[prefix.Length + body.Length];
        prefix.CopyTo(data, 0);
        body.CopyTo(data, prefix.Length);
        return "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Convert.FromBase64String(settings.HmacKey), data));
    }

    public HttpRequestMessage CreateRequest<T>(string url, T value, string audience)
    {
        var body = Encrypt(value);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new ByteArrayContent(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(audience));
        request.Headers.Add(TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(SignatureHeader, Sign(body, timestamp, audience));
        return request;
    }

    public async Task<T> ReadAsync<T>(HttpRequest request, string audience, CancellationToken ct)
    {
        if (!long.TryParse(request.Headers[TimestampHeader], NumberStyles.None,
            CultureInfo.InvariantCulture, out var timestamp) ||
            Math.Abs((decimal)DateTimeOffset.UtcNow.ToUnixTimeSeconds() - timestamp) > 300)
            throw new SecurePayloadException(401, "Missing, invalid or expired webhook timestamp.");

        // Bound memory usage even for requests using chunked transfer encoding.
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (stream.Length + count > 65536)
                throw new SecurePayloadException(413, "Encrypted payload exceeds 64 KiB.");
            stream.Write(buffer, 0, count);
        }
        var body = stream.ToArray();
        var expected = Encoding.ASCII.GetBytes(Sign(body, timestamp, audience));
        var supplied = Encoding.ASCII.GetBytes(request.Headers[SignatureHeader].ToString());
        if (!CryptographicOperations.FixedTimeEquals(expected, supplied))
            throw new SecurePayloadException(401, "Missing or invalid webhook signature.");

        // Authentication and HMAC verification always precede decryption and JSON validation.
        return Decrypt<T>(body);
    }
}
