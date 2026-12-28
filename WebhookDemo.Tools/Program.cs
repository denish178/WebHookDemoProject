using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Webhook.Shared;

var consumerSecrets = GetUserSecretsId(
    "Notification.API/Notification.API.csproj");

var providerSecrets = GetUserSecretsId(
    "EmployeeManagement.API/EmployeeManagement.API.csproj");

var gatewaySecrets = GetUserSecretsId(
    "ApiGateway/ApiGateway.csproj");
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
var command = args.FirstOrDefault() ?? "help";
if (command == "setup")
{
    var existing = new ConfigurationBuilder().AddUserSecrets(consumerSecrets).Build()
        .GetSection("Security").Get<SecurityOptions>();
    if (existing is not null && !existing.IsValid())
        throw new InvalidOperationException("Existing Security secrets are incomplete. Correct or remove them before setup.");
    // Reuse valid Consumer keys on repeated setup; do not silently rotate a running system.
    var keys = existing ?? new SecurityOptions
    {
        EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        HmacKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        JwtKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
    };
    foreach (var secretId in new[] { consumerSecrets, providerSecrets, gatewaySecrets })
    {
        // The Gateway authenticates JWTs but does not decrypt or sign payloads.
        var values = secretId == gatewaySecrets
            ? new[] { ("JwtKey", keys.JwtKey), ("Issuer", keys.Issuer) }
            : new[] { ("EncryptionKey", keys.EncryptionKey), ("HmacKey", keys.HmacKey),
                ("JwtKey", keys.JwtKey), ("Issuer", keys.Issuer) };
        foreach (var (name, value) in values)
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "user-secrets", "set", "--id", secretId, "Security:" + name, value })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException(error);
        }
    }
    Console.WriteLine("Configured API security keys and Gateway JWT settings in local user-secrets stores.");
    Console.WriteLine("Run: dotnet run --project WebhookDemo.Tools -- postman");
}
else if (command is "token" or "postman")
{
    var config = new ConfigurationBuilder().AddUserSecrets(consumerSecrets).AddEnvironmentVariables().Build();
    var settings = config.GetSection("Security").Get<SecurityOptions>() ?? new();
    if (!settings.IsValid()) throw new InvalidOperationException("Run setup or configure Security keys first.");
    var security = new SecurePayload(Options.Create(settings));
    if (command == "token")
    {
        var audience = args.ElementAtOrDefault(1) ?? SecurityAudience.Client;
        if (audience is not (SecurityAudience.Client or SecurityAudience.Provider or SecurityAudience.Callback))
            throw new ArgumentException("Unknown token audience.");
        Console.WriteLine(security.CreateToken(audience));
    }
    else
    {
        var environment = new
        {
            id = Guid.NewGuid(), name = "WebhookDemo Local",
            values = new[]
            {
                new { key = "gatewayUrl", value = "http://localhost:7000", enabled = true },
                new { key = "consumerUrl", value = "http://localhost:7000/consumer", enabled = true },
                new { key = "providerUrl", value = "http://localhost:7000/provider", enabled = true },
                new { key = "clientToken", value = security.CreateToken(SecurityAudience.Client), enabled = true },
                new { key = "providerToken", value = security.CreateToken(SecurityAudience.Provider), enabled = true }
            },
            _postman_variable_scope = "environment"
        };
        var path = Path.Combine(root, "postman", "local.environment.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(environment, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Created postman/local.environment.json (tokens expire in 15 minutes). Import it into Postman.");
    }
}
else
{
    Console.WriteLine("From the repository root: dotnet run --project WebhookDemo.Tools -- <setup|postman|token [audience]>");
}

static string GetUserSecretsId(string projectPath)
{
    var document = System.Xml.Linq.XDocument.Load(projectPath);

    return document.Descendants("UserSecretsId")
        .FirstOrDefault()?.Value
        ?? throw new InvalidOperationException(
            $"UserSecretsId not found in {projectPath}");
}