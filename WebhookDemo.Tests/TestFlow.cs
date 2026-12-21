using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.API.Data;
using EmployeeManagement.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notification.API.Data;
using Ocelot.Requester;
using Webhook.Shared;

namespace WebhookDemo.Tests;

// Both real APIs communicate through TestServer HTTP handlers. SQLite uses real
// isolated files rather than EF's in-memory provider, so constraints/SQL are exercised.
public sealed class TestFlow : IDisposable
{
    public static readonly SecurityOptions Keys = new()
    {
        EncryptionKey = Convert.ToBase64String(Enumerable.Repeat((byte)1, 32).ToArray()),
        HmacKey = Convert.ToBase64String(Enumerable.Repeat((byte)2, 32).ToArray()),
        JwtKey = Convert.ToBase64String(Enumerable.Repeat((byte)3, 32).ToArray())
    };
    public SecurePayload Security { get; } = new(Options.Create(Keys));
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "webhook-tests-" + Guid.NewGuid());
    public string ConsumerFile => Path.Combine(DirectoryPath, "consumer.db");
    public string ProviderFile => Path.Combine(DirectoryPath, "provider.db");
    public WebApplicationFactory<Notification.API.Controllers.WebhookController> Consumer { get; }
    public WebApplicationFactory<EmployeeManagement.API.TestAssemblyMarker> Provider { get; private set; }
    public HttpClient Client { get; }
    public HttpClient ProviderHttp { get; private set; }
    public WebApplicationFactory<ApiGateway.TestAssemblyMarker>? Gateway { get; }
    public HttpClient? GatewayHttp { get; }
    public bool UseGateway { get; }
    public System.Collections.Concurrent.ConcurrentQueue<string> GatewayDownstreamPaths { get; } = new();
    public bool GatewayProviderUnavailable;
    public int CallbackFailuresRemaining;
    public bool ProviderUnavailable;
    public bool LoseAcknowledgement;
    public Func<AcceptedEmployee, Task>? BeforeAcknowledgement;
    public int DelayMilliseconds { get; }

    public TestFlow(bool worker = true, int delayMilliseconds = 500, bool gateway = false)
    {
        DelayMilliseconds = delayMilliseconds;
        UseGateway = gateway;
        Directory.CreateDirectory(DirectoryPath);
        Consumer = new ConsumerFactory(this);
        Provider = new ProviderFactory(this, worker);
        ProviderHttp = Provider.CreateClient();
        Client = Consumer.CreateClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            Security.CreateToken(SecurityAudience.Client));
        if (gateway)
        {
            Gateway = new GatewayFactory(this);
            GatewayHttp = Gateway.CreateClient();
            GatewayHttp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                Security.CreateToken(SecurityAudience.Client));
        }
    }

    public async Task<List<EmployeeRequest>> Submit(params EmployeeInput[] employees)
    {
        using var response = await Client.PostAsJsonAsync("/api/employees", employees);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var batch = await response.Content.ReadFromJsonAsync<Batch>();
        return batch!.Requests;
    }

    public async Task<EmployeeRequest> WaitForFinal(Guid requestId)
    {
        for (var i = 0; i < 200; i++)
        {
            var row = await Client.GetFromJsonAsync<EmployeeRequest>("/api/employees/" + requestId);
            if (row!.Status is EmployeeStatus.Success or EmployeeStatus.Failed) return row;
            await Task.Delay(50);
        }
        throw new TimeoutException("Callback did not complete within 10 seconds.");
    }

    public async Task Seed(EmployeeRequest record)
    {
        using var scope = Consumer.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
        db.EmployeeRequests.Add(record);
        await db.SaveChangesAsync();
    }

    public async Task<HttpResponseMessage> Callback(EmployeeResult result)
    {
        using var request = Security.CreateRequest("/api/webhooks/employee", result, SecurityAudience.Callback);
        return await Client.SendAsync(request);
    }

    public void RestartProvider(bool worker)
    {
        ProviderHttp.Dispose();
        Provider.Dispose();
        Provider = new ProviderFactory(this, worker);
        ProviderHttp = Provider.CreateClient();
    }

    public void Dispose()
    {
        GatewayHttp?.Dispose();
        Client.Dispose();
        ProviderHttp.Dispose();
        Provider.Dispose();
        Consumer.Dispose();
        Gateway?.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(DirectoryPath, true);
    }

    public sealed record Batch(List<EmployeeRequest> Requests);

    private Dictionary<string, string?> Settings(bool provider) => new()
    {
        ["Security:EncryptionKey"] = Keys.EncryptionKey,
        ["Security:HmacKey"] = Keys.HmacKey,
        ["Security:JwtKey"] = Keys.JwtKey,
        ["Security:Issuer"] = Keys.Issuer,
        ["ConnectionStrings:Notification"] = "Data Source=" + ConsumerFile,
        ["ConnectionStrings:Provider"] = "Data Source=" + ProviderFile,
        ["Processing:DelayMilliseconds"] = DelayMilliseconds.ToString(),
        // Isolated API tests use direct TestServer calls; Gateway tests route every hop
        // through the real Ocelot pipeline, including submissions and callbacks.
        ["Provider:BaseUrl"] = UseGateway ? "http://gateway/provider/" : "http://provider/",
        ["Processing:CallbackUrl"] = UseGateway ? "http://gateway/consumer/api/webhooks/employee"
            : "http://consumer/api/webhooks/employee",
        ["Logging:LogLevel:Default"] = "Error",
        ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Error"
    };

    private sealed class ConsumerFactory(TestFlow flow)
        : WebApplicationFactory<Notification.API.Controllers.WebhookController>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(flow.Settings(false)));
            builder.ConfigureTestServices(s => s.AddHttpClient<Notification.API.Services.ProviderClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new RouteHandler(async (request, ct) =>
                {
                    if (flow.ProviderUnavailable) throw new HttpRequestException("Provider offline.");
                    using var invoker = new HttpMessageInvoker(flow.UseGateway
                        ? flow.Gateway!.Server.CreateHandler() : flow.Provider.Server.CreateHandler());
                    var response = await invoker.SendAsync(request, ct);
                    if (response.StatusCode == HttpStatusCode.Accepted)
                    {
                        var accepted = System.Text.Json.JsonSerializer.Deserialize<AcceptedEmployee>(
                            await response.Content.ReadAsByteArrayAsync(ct), ContractJson.Options)!;
                        if (flow.BeforeAcknowledgement is not null) await flow.BeforeAcknowledgement(accepted);
                        if (flow.LoseAcknowledgement)
                        {
                            response.Dispose();
                            throw new HttpRequestException("Acknowledgement lost after durable acceptance.");
                        }
                    }
                    return response;
                })));
        }
    }

    private sealed class ProviderFactory(TestFlow flow, bool worker)
        : WebApplicationFactory<EmployeeManagement.API.TestAssemblyMarker>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(flow.Settings(true)));
            builder.ConfigureTestServices(services =>
            {
                if (!worker)
                {
                    var registration = services.Single(s => s.ImplementationType == typeof(EmployeeProcessingWorker));
                    services.Remove(registration);
                }
                services.AddHttpClient("callback").ConfigurePrimaryHttpMessageHandler(() =>
                    new RouteHandler(async (request, ct) =>
                    {
                        if (Interlocked.Decrement(ref flow.CallbackFailuresRemaining) >= 0)
                            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                        using var invoker = new HttpMessageInvoker(flow.UseGateway
                            ? flow.Gateway!.Server.CreateHandler() : flow.Consumer.Server.CreateHandler());
                        return await invoker.SendAsync(request, ct);
                    }));
            });
        }
    }

    private sealed class GatewayFactory(TestFlow flow) : WebApplicationFactory<ApiGateway.TestAssemblyMarker>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:JwtKey"] = Keys.JwtKey,
                ["Security:Issuer"] = Keys.Issuer,
                ["Logging:LogLevel:Default"] = "Critical"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(flow);
                // Extend the existing Ocelot registration; calling AddOcelot again would
                // bind the route collection twice and fail duplicate-route validation.
                services.AddTransient<GatewayDispatchHandler>();
                services.AddTransient(sp => new GlobalDelegatingHandler(sp.GetRequiredService<GatewayDispatchHandler>()));
            });
        }
    }

    // Replace only Ocelot's network transport. Routing, authentication, header/body
    // forwarding and response propagation still run through the production middleware.
    public sealed class GatewayDispatchHandler(TestFlow flow) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            flow.GatewayDownstreamPaths.Enqueue(uri.AbsolutePath);
            if (uri.Port == 5086 && flow.GatewayProviderUnavailable)
                throw new HttpRequestException("Provider unavailable behind the Gateway.");
            using var invoker = new HttpMessageInvoker(uri.Port switch
            {
                5123 => flow.Consumer.Server.CreateHandler(),
                5086 => flow.Provider.Server.CreateHandler(),
                _ => throw new InvalidOperationException("Unexpected Gateway downstream destination.")
            });
            return await invoker.SendAsync(request, ct);
        }
    }

    private sealed class RouteHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }
}
