namespace Webhook.Shared;

public sealed class SecurityOptions
{
    public string EncryptionKey { get; set; } = "";
    public string HmacKey { get; set; } = "";
    public string JwtKey { get; set; } = "";
    public string Issuer { get; set; } = "WebhookDemo";

    public bool IsValid()
    {
        try
        {
            return !string.IsNullOrWhiteSpace(Issuer) &&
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
