namespace Webhook.Shared;

// The Gateway only needs JWT settings; payload encryption/HMAC keys remain with the APIs.
public class JwtOptions
{
    public string JwtKey { get; set; } = "";
    public string Issuer { get; set; } = "WebhookDemo";

    public bool HasValidJwtSettings()
    {
        try
        {
            return !string.IsNullOrWhiteSpace(Issuer) && Convert.FromBase64String(JwtKey).Length == 32;
        }
        catch (FormatException) { return false; }
    }
}

public sealed class SecurityOptions : JwtOptions
{
    public string EncryptionKey { get; set; } = "";
    public string HmacKey { get; set; } = "";

    public bool IsValid()
    {
        try
        {
            return HasValidJwtSettings() &&
                Convert.FromBase64String(EncryptionKey).Length == 32 &&
                Convert.FromBase64String(HmacKey).Length == 32 &&
                Convert.FromBase64String(JwtKey).Length == 32 &&
                EncryptionKey != HmacKey && HmacKey != JwtKey && EncryptionKey != JwtKey;
        }
        catch (FormatException) { return false; }
    }
}

public static class SecurityAudience
{
    public const string Provider = "employee-provider";
    public const string Callback = "notification-callback";
    public const string Client = "notification-client";
}
