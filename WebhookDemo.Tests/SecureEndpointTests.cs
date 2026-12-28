using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using Webhook.Shared;

namespace WebhookDemo.Tests;

public sealed class SecureEndpointTests
{
    [Theory]
    [InlineData(false, "missing-jwt", 401)]
    [InlineData(true, "missing-jwt", 401)]
    [InlineData(false, "expired-jwt", 401)]
    [InlineData(true, "expired-jwt", 401)]
    [InlineData(false, "wrong-issuer", 401)]
    [InlineData(true, "wrong-issuer", 401)]
    [InlineData(false, "wrong-audience", 401)]
    [InlineData(true, "wrong-audience", 401)]
    [InlineData(false, "missing-signature", 401)]
    [InlineData(true, "missing-signature", 401)]
    [InlineData(false, "invalid-signature", 401)]
    [InlineData(true, "invalid-signature", 401)]
    [InlineData(false, "missing-timestamp", 401)]
    [InlineData(true, "missing-timestamp", 401)]
    [InlineData(false, "expired-timestamp", 401)]
    [InlineData(true, "expired-timestamp", 401)]
    [InlineData(false, "invalid-envelope", 400)]
    [InlineData(true, "invalid-envelope", 400)]
    [InlineData(false, "invalid-schema", 400)]
    [InlineData(true, "invalid-schema", 400)]
    [InlineData(false, "oversized-body", 413)]
    [InlineData(true, "oversized-body", 413)]
    public async Task Endpoints_EnforceAuthenticationSignatureEncryptionAndSchema(
        bool callback, string scenario, int expectedStatus)
    {
        using var flow = new TestFlow(worker: false);
        var audience = callback ? SecurityAudience.Callback : SecurityAudience.Provider;
        var path = callback ? "/api/webhooks/employee" : "/api/employees";
        using var request = flow.Security.CreateRequest(path, new { invalid = true }, audience);
        switch (scenario)
        {
            case "missing-jwt":
                // Clear HttpClient's default client token as well as the request token.
                flow.Client.DefaultRequestHeaders.Authorization = null;
                request.Headers.Authorization = null;
                break;
            case "expired-jwt":
                // Construct a fully expired token with a valid earlier not-before value.
                var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                    TestFlow.Keys.Issuer, audience, null, DateTime.UtcNow.AddHours(-2),
                    DateTime.UtcNow.AddHours(-1), new Microsoft.IdentityModel.Tokens.SigningCredentials(
                        new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(Convert.FromBase64String(TestFlow.Keys.JwtKey)),
                        Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256));
                request.Headers.Authorization = new("Bearer", new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token));
                break;
            case "wrong-issuer":
                var wrongIssuer = new SecurePayload(Options.Create(new SecurityOptions
                {
                    EncryptionKey = TestFlow.Keys.EncryptionKey, HmacKey = TestFlow.Keys.HmacKey,
                    JwtKey = TestFlow.Keys.JwtKey, Issuer = "OtherIssuer"
                }));
                request.Headers.Authorization = new("Bearer", wrongIssuer.CreateToken(audience));
                break;
            case "wrong-audience":
                request.Headers.Authorization = new("Bearer", flow.Security.CreateToken("unrelated-api"));
                break;
            case "missing-signature": request.Headers.Remove(SecurePayload.SignatureHeader); break;
            case "invalid-signature":
                request.Headers.Remove(SecurePayload.SignatureHeader);
                request.Headers.Add(SecurePayload.SignatureHeader, "sha256=invalid");
                break;
            case "missing-timestamp": request.Headers.Remove(SecurePayload.TimestampHeader); break;
            case "expired-timestamp":
                request.Headers.Remove(SecurePayload.TimestampHeader);
                request.Headers.Add(SecurePayload.TimestampHeader, DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds().ToString());
                break;
            case "invalid-envelope":
            case "oversized-body":
                var body = Encoding.UTF8.GetBytes(scenario == "invalid-envelope" ? "{}" : new string('x', 65537));
                request.Content = new ByteArrayContent(body);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                var timestamp = long.Parse(request.Headers.GetValues(SecurePayload.TimestampHeader).Single());
                request.Headers.Remove(SecurePayload.SignatureHeader);
                request.Headers.Add(SecurePayload.SignatureHeader, flow.Security.Sign(body, timestamp, audience));
                break;
        }
        using var response = await (callback ? flow.Client : flow.ProviderHttp).SendAsync(request);
        Assert.Equal((HttpStatusCode)expectedStatus, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/employees", SecurityAudience.Callback)]
    [InlineData("/api/webhooks/employee", SecurityAudience.Client)]
    public async Task Consumer_SeparatesClientAndCallbackPermissions(string path, string audience)
    {
        using var flow = new TestFlow(worker: false);
        using var request = flow.Security.CreateRequest(path, new { }, audience);
        using var response = await flow.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_RequiresClientAuthentication()
    {
        using var flow = new TestFlow(worker: false);
        flow.Client.DefaultRequestHeaders.Authorization = null;
        using var response = await flow.Client.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void Encryption_RoundTripsAndUsesFreshNonces()
    {
        var security = new SecurePayload(Options.Create(TestFlow.Keys));
        var employee = new EmployeeInput("Amit", "IT");
        var first = security.Encrypt(employee);
        var second = security.Encrypt(employee);
        Assert.NotEqual(first, second);
        Assert.Equal(employee, security.Decrypt<EmployeeInput>(first));
        Assert.Equal(employee, security.Decrypt<EmployeeInput>(second));
        Assert.DoesNotContain("Amit", Encoding.UTF8.GetString(first));
    }
}
