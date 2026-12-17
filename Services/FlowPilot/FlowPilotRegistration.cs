using System.Text;
using System.Threading.RateLimiting;
using DocumentRAG.Models.Options;
using DocumentRAG.Services.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace DocumentRAG.Services.FlowPilot;

/// <summary>FlowPilot-lite: login (JWT + roles) and the Procurement integration, registered in one place.</summary>
public static class FlowPilotRegistration
{
    public const string ProcurementHttpClient = "procurement";
    public const string AuthRateLimit = "auth";

    public static IServiceCollection AddFlowPilot(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<FlowPilotOptions>(configuration.GetSection(FlowPilotOptions.SectionName));

        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        var flowPilot = configuration.GetSection(FlowPilotOptions.SectionName).Get<FlowPilotOptions>() ?? new FlowPilotOptions();

        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey is missing or shorter than 32 characters (see appsettings.Development.json).");
        }

        // ---- Database: users, refresh tokens, proposals, shadow evaluations (SQLite file) ----
        Directory.CreateDirectory(Path.Combine(environment.ContentRootPath, "App_Data"));
        services.AddDbContext<FlowPilotDbContext>(options => options.UseSqlite(flowPilot.ConnectionString));

        // ---- Step 1: JWT login ----
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };
            });

        services.AddAuthorization();
        services.AddScoped<TokenService>();
        services.AddScoped<AuthService>();

        // Login and register: at most 10 tries a minute per address (slows down password guessing).
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AuthRateLimit, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        });

        // ---- Steps 2-5: the Procurement app ----
        var acceptDevCertificate = environment.IsDevelopment() && flowPilot.AcceptLocalDevCertificate;

        Func<HttpMessageHandler> handler = () =>
        {
            var result = new HttpClientHandler();

            if (acceptDevCertificate)
            {
                // Development only, and only for localhost: the ASP.NET dev certificate may not be trusted on this PC.
                result.ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
                    errors == System.Net.Security.SslPolicyErrors.None || request.RequestUri?.IsLoopback == true;
            }

            return result;
        };

        services.AddHttpClient(ProcurementHttpClient, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(handler);

        services.AddHttpClient<ProcurementClient>(client =>
            {
                client.BaseAddress = new Uri(flowPilot.ProcurementBaseUrl);
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(handler);

        services.AddSingleton<ProcurementSpec>();
        services.AddScoped<ProcurementTools>();
        services.AddScoped<ProposalService>();
        services.AddScoped<ProcurementAgent>();

        // ---- Step 6: shadow mode ----
        services.AddSingleton<ShadowQueue>();
        services.AddScoped<ShadowReviewer>();
        services.AddScoped<ShadowService>();
        services.AddHostedService<ShadowWorker>();

        return services;
    }

    /// <summary>Creates the database file on first start; in Development, the fictional demo users.</summary>
    public static async Task InitializeFlowPilotAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<FlowPilotDbContext>();
        await db.Database.EnsureCreatedAsync();

        var options = scope.ServiceProvider.GetRequiredService<IOptions<FlowPilotOptions>>().Value;

        if (app.Environment.IsDevelopment() && options.SeedDemoUsers && options.DemoPassword.Length >= 8)
        {
            var auth = scope.ServiceProvider.GetRequiredService<AuthService>();
            await auth.SeedDemoUsersAsync(options.DemoPassword, CancellationToken.None);
        }
    }
}
