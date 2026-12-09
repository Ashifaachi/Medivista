using MediVista.Core.Data;
using MediVista.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MediVista.Core.Infrastructure;

public interface ICurrentUser
{
    int? UserId { get; }
    string? Username { get; }
    string? Role { get; }
}

public interface IClock
{
    DateTime UtcNow { get; }
    /// <summary>Hospital local time.</summary>
    DateTime Now { get; }
    DateOnly Today { get; }
    DateTime ToLocal(DateTime utc);
    DateTime ToUtc(DateTime local);
}

public class HospitalClock : IClock
{
    private readonly TimeZoneInfo _tz;
    public HospitalClock(string timeZoneId)
    {
        _tz = FindTimeZone(timeZoneId);
    }

    // IANA ids ("Asia/Kolkata") need ICU on Windows, which older Windows 10 builds lack;
    // fall back to the equivalent Windows id (and vice versa on Linux).
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Asia/Kolkata"] = "India Standard Time",
        ["Asia/Calcutta"] = "India Standard Time",
        ["India Standard Time"] = "Asia/Kolkata",
    };

    public static TimeZoneInfo FindTimeZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            if (Aliases.TryGetValue(id, out var alt)) return TimeZoneInfo.FindSystemTimeZoneById(alt);
            throw;
        }
    }
    public virtual DateTime UtcNow => DateTime.UtcNow;
    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, _tz);
    public DateOnly Today => DateOnly.FromDateTime(Now);
    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _tz);
    public DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _tz);
}

/// <summary>A rule of the hospital was broken; shown to the user as-is (HTTP 400).</summary>
public class BusinessException : Exception
{
    public BusinessException(string message) : base(message) { }
}

public class NotFoundException : Exception
{
    public NotFoundException(string what) : base($"{what} not found.") { }
}

/// <summary>Concurrency-safe running numbers (UHID, bill no, token...). Inside a transaction, a rollback also rolls back the number.</summary>
public class NumberingService
{
    private readonly AppDbContext _db;
    public NumberingService(AppDbContext db) => _db = db;

    public async Task<long> NextAsync(string key)
    {
        // Single atomic statement: safe with many counters working at once.
        var conn = _db.Database.GetDbConnection();
        var wasClosed = conn.State == System.Data.ConnectionState.Closed;
        if (wasClosed) await conn.OpenAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = """
                INSERT INTO "NumberSequences" ("Key", "LastValue") VALUES (@k, 1)
                ON CONFLICT ("Key") DO UPDATE SET "LastValue" = "NumberSequences"."LastValue" + 1
                RETURNING "LastValue";
                """;
            var p = cmd.CreateParameter();
            p.ParameterName = "k";
            p.Value = key;
            cmd.Parameters.Add(p);
            return Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }
        finally
        {
            if (wasClosed) await conn.CloseAsync();
        }
    }
}

public class AuditService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    public AuditService(AppDbContext db, ICurrentUser user, IClock clock)
    {
        _db = db; _user = user; _clock = clock;
    }

    /// <summary>Queues an audit entry; it is written with the next SaveChanges.</summary>
    public void Log(string action, string entity, object? entityId, string? details = null)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Timestamp = _clock.UtcNow,
            Username = _user.Username,
            Action = action,
            Entity = entity,
            EntityId = entityId?.ToString(),
            Details = details is { Length: > 2000 } ? details[..2000] : details
        });
    }
}

public static class Money
{
    public static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}

public static class DbExtensions
{
    /// <summary>Runs the work in a database transaction, joining one that is already open.</summary>
    public static async Task<T> InTransactionAsync<T>(this AppDbContext db, Func<Task<T>> work)
    {
        if (db.Database.CurrentTransaction != null) return await work();
        // The execution strategy retries the whole unit on a dropped connection (useful with cloud databases).
        var strategy = db.Database.CreateExecutionStrategy();
        var attempt = 0;
        return await strategy.ExecuteAsync(async () =>
        {
            if (attempt++ > 0) db.ChangeTracker.Clear();   // work reloads everything it needs
            await using var tx = await db.Database.BeginTransactionAsync();
            var result = await work();
            await tx.CommitAsync();
            return result;
        });
    }
}

public static class InvestigationNumbers
{
    /// <summary>ORD + yyMMdd + 4 digits, e.g. ORD2612090001.</summary>
    public static async Task<string> NextOrderNoAsync(NumberingService numbers, IClock clock)
    {
        var d = clock.Now.ToString("yyMMdd");
        return $"ORD{d}{await numbers.NextAsync($"ORD-{d}"):D4}";
    }

    /// <summary>Lab sample (accession) number: S + yyMMdd + 4 digits.</summary>
    public static async Task<string> NextSampleNoAsync(NumberingService numbers, IClock clock)
    {
        var d = clock.Now.ToString("yyMMdd");
        return $"S{d}{await numbers.NextAsync($"SMP-{d}"):D4}";
    }
}
