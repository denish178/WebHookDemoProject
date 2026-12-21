using EmployeeManagement.API.Data;
using EmployeeManagement.API.Services;
using Microsoft.EntityFrameworkCore;
using Webhook.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSecureWebhooks(builder.Configuration, SecurityAudience.Provider);
builder.Services.AddDbContext<ProviderDbContext>(options => options.UseSqlite(
    builder.Configuration.GetConnectionString("Provider") ?? "Data Source=provider.db"));
builder.Services.AddOptions<ProcessingOptions>()
    .Bind(builder.Configuration.GetSection("Processing"))
    .Validate(o => o.DelayMilliseconds is >= 0 and <= 60000 &&
        Uri.TryCreate(o.CallbackUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https", "Configure a valid callback URL and a delay between 0 and 60000 ms.")
    .ValidateOnStart();
// The callback destination is operator configuration, never a URL supplied by a client.
builder.Services.AddHttpClient("callback", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHostedService<EmployeeProcessingWorker>();

var app = builder.Build();
// EnsureCreated is suitable for this demo's initial schema. Use EF migrations for schema upgrades.
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<ProviderDbContext>().Database.EnsureCreated();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program { }
