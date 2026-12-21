using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Webhook.Shared;

public static class ServiceExtensions
{
    public static IServiceCollection AddSecureWebhooks(this IServiceCollection services,
        IConfiguration configuration, params string[] audiences)
    {
        services.AddOptions<SecurityOptions>().Bind(configuration.GetSection("Security"))
            .Validate(s => s.IsValid(), "Configure three distinct Base64 32-byte Security keys. Run the setup tool.")
            .ValidateOnStart();
        services.AddSingleton<SecurePayload>();
        services.AddProblemDetails();
        services.AddExceptionHandler<SecurePayloadExceptionHandler>();
        return services.AddWebhookJwtAuthentication(configuration, audiences);
    }

    public static IServiceCollection AddWebhookJwtAuthentication(this IServiceCollection services,
        IConfiguration configuration, params string[] audiences)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection("Security"))
            .Validate(s => s.HasValidJwtSettings(), "Configure a Base64 32-byte Security:JwtKey and Security:Issuer. Run the setup tool.")
            .ValidateOnStart();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, security) =>
            {
                var settings = security.Value;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = settings.Issuer,
                    ValidateAudience = true, ValidAudiences = audiences,
                    ValidateLifetime = true, RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true, RequireSignedTokens = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(settings.JwtKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(5)
                };
            });
        services.AddAuthorization(options =>
        {
            foreach (var audience in audiences)
                options.AddPolicy(audience, policy => policy.RequireAuthenticatedUser()
                    .RequireClaim("aud", audience));
        });
        return services;
    }
}

internal sealed class SecurePayloadExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not SecurePayloadException error) return false;
        context.Response.StatusCode = error.Status;
        await context.Response.WriteAsJsonAsync(new { error = error.Message }, cancellationToken);
        return true;
    }
}
