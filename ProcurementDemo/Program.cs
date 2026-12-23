using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using ProcurementDemo.Data;
using ProcurementDemo.Services;

// The fictional "existing company app" for FlowPilot-lite.
// It knows nothing about AI. It has its own database, its own rules, and trusts the same JWT login.

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// ---------------- Observability: OpenTelemetry (continues FlowPilot's traces) ----------------
builder.AddProcurementTelemetry();

// ---------------- Database (SQLite file, created on first start) ----------------
var connectionString = builder.Configuration.GetConnectionString("Procurement") ?? "Data Source=App_Data/procurement.db";
Directory.CreateDirectory(Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
builder.Services.AddDbContext<ProcurementDbContext>(options => options.UseSqlite(connectionString));

// ---------------- Who is calling: the same JWTs FlowPilot's login issues ----------------
var signingKey = builder.Configuration["Jwt:SigningKey"];

if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey is missing or shorter than 32 characters (see appsettings.Development.json).");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Keep claim names as they are in the token ("sub", "name", "role").
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "name",
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorization();

// ---------------- Webhook to FlowPilot ----------------
var acceptLocalDevCertificate = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("FlowPilot:AcceptLocalDevCertificate");

builder.Services.AddHttpClient<FlowPilotNotifier>()
    .ConfigurePrimaryHttpMessageHandler(() =>
    {
        var handler = new HttpClientHandler();

        if (acceptLocalDevCertificate)
        {
            // Development only, and only for localhost: the ASP.NET dev certificate may not be trusted on this PC.
            handler.ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
                errors == System.Net.Security.SslPolicyErrors.None || request.RequestUri?.IsLoopback == true;
        }

        return handler;
    });

// ---------------- Swagger: the "menu" FlowPilot imports as agent tools ----------------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Procurement API (fictional demo)",
        Version = "v1",
        Description = "Purchase requests passing Procurement review -> Finance review -> Manager approval."
    });

    // Route names ("ListPurchaseRequests", ...) become the operationIds = the agent's tool names.
    options.CustomOperationIds(api => api.ActionDescriptor.AttributeRouteInfo?.Name);

    // The /// comments become summaries = the tool descriptions the model reads.
    var xmlFile = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    options.IncludeXmlComments(xmlFile);

    // The "Authorize" button in Swagger UI: paste a token from FlowPilot's /auth/login.
    var bearer = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };

    options.AddSecurityDefinition("Bearer", bearer);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { { bearer, new List<string>() } });
});

var app = builder.Build();

// ---------------- Create the database and the fictional data ----------------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
    db.Database.EnsureCreated();

    if (app.Configuration.GetValue<bool>("SeedDemoData"))
    {
        SeedData.Seed(db);
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseTraceIdHeader();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
