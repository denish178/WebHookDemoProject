using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Webhook.Shared;

var builder = WebApplication.CreateBuilder(args);

// Step 1: Load explicit upstream -> downstream routes. Environment variables and CLI
// arguments are applied last so deployments can override routes without editing JSON.
builder.Configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: false)
    .AddEnvironmentVariables().AddCommandLine(args);

// Step 2: Validate JWTs at the edge. Each Ocelot route additionally requires its own
// audience claim, separating Postman clients, Provider submissions and callbacks.
// The Gateway receives only JWT settings, never the payload encryption or HMAC keys.
builder.Services.AddWebhookJwtAuthentication(builder.Configuration,
    SecurityAudience.Client, SecurityAudience.Provider, SecurityAudience.Callback);
builder.Services.AddOcelot(builder.Configuration);

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

// Step 3: Ocelot forwards the body, Authorization and X-Webhook-* headers unchanged.
// The destination API repeats JWT validation, verifies HMAC, decrypts and processes.
// Keep this as a middleware pipeline: Ocelot does not use controller/minimal endpoints.
await app.UseOcelot();
await app.RunAsync();
