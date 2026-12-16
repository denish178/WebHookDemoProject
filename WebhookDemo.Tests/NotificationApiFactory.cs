using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace WebhookDemo.Tests;

public class NotificationApiFactory
    : WebApplicationFactory<Notification.API.Controllers.WebhookController>
{
    public const string TestSecret = "my-test-secret-for-webhook-testing";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((context, config) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["Webhook:Secret"] =
                    Convert.ToBase64String(
                        System.Text.Encoding.UTF8.GetBytes(TestSecret))
            };

            config.AddInMemoryCollection(settings);
        });
    }
}