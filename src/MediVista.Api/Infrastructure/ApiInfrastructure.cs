using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediVista.Core.Entities;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace MediVista.Api.Infrastructure;

public class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _http;
    public HttpCurrentUser(IHttpContextAccessor http) => _http = http;
    private ClaimsPrincipal? P => _http.HttpContext?.User;
    public int? UserId => int.TryParse(P?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string? Username => P?.FindFirstValue(ClaimTypes.Name);
    public string? Role => P?.FindFirstValue(ClaimTypes.Role);
}

public class TokenService
{
    private readonly IConfiguration _cfg;
    public TokenService(IConfiguration cfg) => _cfg = cfg;

    public (string token, DateTime expires) Create(AppUser u)
    {
        var hours = _cfg.GetValue("Jwt:ExpiryHours", 12);
        var expires = DateTime.UtcNow.AddHours(hours);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new Claim(ClaimTypes.Name, u.Username),
            new Claim(ClaimTypes.Role, u.Role),
            new Claim("full_name", u.FullName),
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_cfg["Jwt:Key"]!));
        var jwt = new JwtSecurityToken(
            issuer: _cfg["Jwt:Issuer"] ?? "MediVista", audience: _cfg["Jwt:Audience"] ?? "MediVista",
            claims: claims, expires: expires, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}

/// <summary>Turns known errors into clear JSON messages for the desktop app.</summary>
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _log;
    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> log) { _next = next; _log = log; }

    public async Task Invoke(HttpContext ctx)
    {
        try { await _next(ctx); }
        catch (BusinessException ex) { await Write(ctx, 400, "Not allowed", ex.Message); }
        catch (NotFoundException ex) { await Write(ctx, 404, "Not found", ex.Message); }
        catch (DbUpdateConcurrencyException)
        {
            await Write(ctx, 409, "Conflict", "Someone else changed this record just now. Reload and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" } pg)
        {
            await Write(ctx, 409, "Duplicate", $"A record with the same value already exists ({pg.ConstraintName}).");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Unhandled error on {Path}", ctx.Request.Path);
            await Write(ctx, 500, "Server error", "Something went wrong on the server. The error has been logged.");
        }
    }

    private static readonly JsonSerializerOptions ErrorJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping   // keep ' and ₹ readable
    };

    private static Task Write(HttpContext ctx, int status, string title, string detail)
    {
        if (ctx.Response.HasStarted) return Task.CompletedTask;
        ctx.Response.Clear();
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json";
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(new ApiError { Title = title, Detail = detail, Status = status },
            ErrorJson));
    }
}
