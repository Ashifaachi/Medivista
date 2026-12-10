using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using MediVista.Api.Infrastructure;
using MediVista.Core.Data;
using MediVista.Core.Infrastructure;
using MediVista.Core.Services;
using MediVista.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// ---------- Database ----------
var connStr = cfg.GetConnectionString("Default")
              ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.");
// Database:Password (env Database__Password) overrides the password in the connection string,
// so a password containing ; ' or = needs no escaping by whoever sets it.
if (cfg["Database:Password"] is { Length: > 0 } dbPassword)
    connStr = new Npgsql.NpgsqlConnectionStringBuilder(connStr) { Password = dbPassword }.ConnectionString;
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connStr, n => n.EnableRetryOnFailure(3)));

// ---------- App services ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton<IClock>(new HospitalClock(cfg["Hospital:TimeZone"] ?? "Asia/Kolkata"));
builder.Services.AddScoped<NumberingService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<PatientService>();
builder.Services.AddScoped<AppointmentService>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<OpVisitService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<InvestigationService>();
builder.Services.AddScoped<EmrService>();
builder.Services.AddScoped<StockLedger>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<PharmacyService>();
builder.Services.AddScoped<PharmacyReportService>();
builder.Services.AddScoped<InpatientService>();
builder.Services.AddScoped<DischargeSummaryService>();
builder.Services.AddScoped<NursingService>();
builder.Services.AddScoped<OtService>();
builder.Services.AddScoped<EmergencyService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<PrintService>();

// ---------- Auth ----------
var jwtKey = cfg["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be set to a secret of at least 32 characters.");
if (!builder.Environment.IsDevelopment() && (jwtKey.StartsWith("CHANGE-THIS", StringComparison.OrdinalIgnoreCase) || jwtKey.StartsWith("change-me", StringComparison.OrdinalIgnoreCase)))
    throw new InvalidOperationException("Set a real Jwt:Key (environment variable Jwt__Key) before running in production.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = cfg["Jwt:Issuer"] ?? "MediVista",
        ValidateAudience = true, ValidAudience = cfg["Jwt:Audience"] ?? "MediVista",
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(1)
    };
});
builder.Services.AddAuthorization(o =>
{
    foreach (var (policy, roles) in Policies.Map) o.AddPolicy(policy, p => p.RequireRole(roles));
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

// Brute-force protection on login: N attempts per minute per IP (default 10).
var loginLimit = cfg.GetValue("Security:LoginAttemptsPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginLimit, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MediVista Hospital ERP API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Paste the token from POST /api/auth/login"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>()
    });
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    var origins = cfg.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
    if (origins.Length > 0) p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddHealthChecks();

// Behind a cloud load balancer / reverse proxy (Render, Azure, Nginx, Caddy) the real client
// IP and scheme arrive in X-Forwarded-* headers. Only trust them when told to, otherwise a
// client could spoof its IP to dodge the login rate limit.
var trustProxy = cfg.GetValue("Proxy:TrustForwardedHeaders", false);
if (trustProxy)
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                           | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
        o.ForwardLimit = 1;
    });

var app = builder.Build();
if (trustProxy) app.UseForwardedHeaders();

// ---------- Database migrate + seed ----------
if (cfg.GetValue("Database:AutoMigrate", true))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    try
    {
        await db.Database.MigrateAsync();
    }
    catch (Npgsql.NpgsqlException ex)
    {
        // Plain message instead of a stack trace: this is what someone starting the server sees.
        var wrongPassword = ex is Npgsql.PostgresException pg && pg.SqlState == "28P01";
        var reason = wrongPassword
            ? "the database password is wrong."
            : "PostgreSQL is not running or cannot be reached (check it is installed and started, port 5432).";
        Console.Error.WriteLine();
        Console.Error.WriteLine($"  MediVista cannot connect to the database: {reason}");
        Console.Error.WriteLine($"  Details: {ex.Message}");
        Console.Error.WriteLine();
        // Distinct exit codes let the Windows launcher react (2 = ask for the password again).
        Environment.ExitCode = wrongPassword ? 2 : 3;
        return;
    }
    await DataSeeder.SeedEssentialsAsync(db, cfg["Seed:AdminPassword"] ?? "Admin@123");
    if (cfg.GetValue("Seed:ResetAdminPassword", false) && await DataSeeder.ResetAdminPasswordAsync(db, cfg["Seed:AdminPassword"] ?? "Admin@123"))
    {
        Console.WriteLine();
        Console.WriteLine("  The 'admin' password has been reset to: Admin@123  (account unlocked).");
        Console.WriteLine("  Log in with  admin / Admin@123  and set a new password.");
        Console.WriteLine();
    }
    if (cfg.GetValue("Seed:DemoData", false))
    {
        await DataSeeder.SeedDemoAsync(db);
        await DataSeeder.SeedDemoPhase2Async(db);
    }
    await DataSeeder.SeedInvestigationCatalogAsync(db);
    await DataSeeder.SeedDrugMasterAsync(db);
    await DataSeeder.SeedPharmacyEssentialsAsync(db);
    if (cfg.GetValue("Seed:DemoData", false)) await DataSeeder.SeedDemoPhase3Async(db);
    await DataSeeder.SeedInpatientEssentialsAsync(db);
    await DataSeeder.SeedOtEssentialsAsync(db);
    if (cfg.GetValue("Seed:DemoData", false)) { await DataSeeder.SeedDemoPhase4Async(db); await DataSeeder.SeedDemoNursingAsync(db); await DataSeeder.SeedDemoOtAsync(db); await DataSeeder.SeedDemoEmergencyAsync(db); }
}

app.UseMiddleware<ErrorHandlingMiddleware>();
if (cfg.GetValue("Swagger:Enabled", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.DocumentTitle = "MediVista API");
}
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
var swaggerOn = cfg.GetValue("Swagger:Enabled", true);
app.MapGet("/", () => swaggerOn ? Results.Redirect("/swagger") : Results.Ok(new { service = "MediVista Hospital ERP API", status = "running" }))
   .AllowAnonymous().ExcludeFromDescription();

app.Run();

public partial class Program { }
