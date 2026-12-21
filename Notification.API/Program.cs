using Microsoft.EntityFrameworkCore;
using Notification.API.Data;
using Notification.API.Services;
using Webhook.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSecureWebhooks(builder.Configuration, SecurityAudience.Client, SecurityAudience.Callback);
builder.Services.AddDbContext<NotificationDbContext>(options => options.UseSqlite(
    builder.Configuration.GetConnectionString("Notification") ?? "Data Source=notification.db"));
builder.Services.AddHttpClient<ProviderClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Provider:BaseUrl"] ?? "http://localhost:7000/provider/");
    client.Timeout = TimeSpan.FromSeconds(10);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.EnsureCreated();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program { }
