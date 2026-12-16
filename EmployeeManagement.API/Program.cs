using EmployeeManagement.API.Services;

var builder = WebApplication.CreateBuilder(args);

// Register Controllers
builder.Services.AddControllers();

// Register OpenAPI
builder.Services.AddOpenApi();

// Register WebhookService with HttpClient
builder.Services.AddHttpClient<WebhookService>(client =>
{
    client.BaseAddress = new Uri("http://localhost:5123/");
});

var app = builder.Build();

// Configure HTTP pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapControllers();

app.Run();

public partial class Program { }