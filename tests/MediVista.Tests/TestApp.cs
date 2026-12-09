using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediVista.Core.Infrastructure;
using MediVista.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MediVista.Tests;

public class TestClock : HospitalClock
{
    public TimeSpan Offset { get; set; }
    public TestClock() : base("Asia/Kolkata") { }
    public override DateTime UtcNow => DateTime.UtcNow + Offset;
}

/// <summary>Runs the real API against a fresh PostgreSQL test database with demo data.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    public static readonly string ConnStr =
        Environment.GetEnvironmentVariable("MEDIVISTA_TEST_DB")
        ?? "Host=localhost;Port=5432;Database=medivista_test;Username=postgres;Password=postgres";

    public TestClock Clock { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public TestApp()
    {
        var b = new NpgsqlConnectionStringBuilder(ConnStr);
        var dbName = b.Database!;
        b.Database = "postgres";
        using var conn = new NpgsqlConnection(b.ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE)";
        cmd.ExecuteNonQuery();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting is visible to Program.cs while it is still building (ConfigureAppConfiguration is not).
        builder.UseSetting("ConnectionStrings:Default", ConnStr);
        builder.UseSetting("Jwt:Key", "test-secret-key-that-is-long-enough-1234567890");
        builder.UseSetting("Seed:DemoData", "true");
        builder.UseSetting("Seed:AdminPassword", "Admin@123");
        builder.UseSetting("Security:LoginAttemptsPerMinute", "10000");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IClock>();
            s.AddSingleton<IClock>(Clock);
        });
    }

    public async Task<HttpClient> LoginAsync(string user, string password = "Demo@123")
    {
        var c = CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = user, Password = password });
        r.EnsureSuccessStatusCode();
        var body = await r.Content.ReadFromJsonAsync<LoginResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
        return c;
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<TestApp> { }

public static class HttpExt
{
    public static async Task<T> Ok<T>(this Task<HttpResponseMessage> call)
    {
        var r = await call;
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, TestApp.Json)!;
    }

    public static async Task<string> Fails(this Task<HttpResponseMessage> call, HttpStatusCode expected = HttpStatusCode.BadRequest)
    {
        var r = await call;
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Expected {(int)expected}, got {(int)r.StatusCode}: {text}");
        return text;
    }

    public static Task<HttpResponseMessage> Post(this HttpClient c, string url, object body) =>
        c.PostAsync(url, JsonContent.Create(body, body.GetType(), options: TestApp.Json));

    public static Task<HttpResponseMessage> Put(this HttpClient c, string url, object body) =>
        c.PutAsync(url, JsonContent.Create(body, body.GetType(), options: TestApp.Json));
}
