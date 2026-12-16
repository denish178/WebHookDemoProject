
using EmployeeManagement.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RichardSzalay.MockHttp;

namespace WebhookDemo.Tests;

public class EmployeeManagementApiFactory
    : WebApplicationFactory<EmployeeManagement.API.TestAssemblyMarker>
{
    private readonly HttpMessageHandler _messageHandler;

    public MockHttpMessageHandler MockHandler { get; } = new();

    public EmployeeManagementApiFactory(bool simulateTimeout = false)
    {
        _messageHandler = simulateTimeout
            ? new TimeoutHandler()
            : MockHandler;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((context, config) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["Webhook:Secret"] =
                    Convert.ToBase64String(
                        System.Text.Encoding.UTF8.GetBytes(
                            "test-secret-for-sender"))
            };

            config.AddInMemoryCollection(settings);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<HttpMessageHandler>();

            services.AddHttpClient<WebhookService>(client =>
            {
                client.BaseAddress = new Uri("http://localhost:5123/");
            })
            .ConfigurePrimaryHttpMessageHandler(() => _messageHandler);
        });
    }

    private class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            throw new TaskCanceledException(
                "Simulated webhook timeout.");
        }
    }
}
