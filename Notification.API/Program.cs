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

app.UseExceptionHandler(); //Unhandled exceptions ko centrally handle karta hai.

if (app.Environment.IsDevelopment()) app.MapOpenApi(); //Development environment mein OpenAPI document expose karta hai.
 
app.UseAuthentication(); //JWT authentication.
app.UseAuthorization(); //Authorization.

app.MapControllers(); //Controller endpoints map karta hai.
app.Run(); //Starts the Application.

public partial class Program { } //helps testing projects to access Program class , especially integration testing.
