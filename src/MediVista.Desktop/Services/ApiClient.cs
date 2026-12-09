using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediVista.Shared;

namespace MediVista.Desktop.Services;

/// <summary>An error the server explained — show <see cref="Exception.Message"/> to the user.</summary>
public class ApiException : Exception
{
    public HttpStatusCode Status { get; }
    public ApiException(HttpStatusCode status, string message) : base(message) => Status = status;
}

/// <summary>Talks to the MediVista API (local server or online).</summary>
public class ApiClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private HttpClient _http = new();
    public string BaseUrl { get; private set; } = "";
    public event Action? SessionExpired;

    public void Configure(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl + "/"), Timeout = TimeSpan.FromSeconds(60) };
    }

    public void SetToken(string? token) =>
        _http.DefaultRequestHeaders.Authorization = token == null ? null : new AuthenticationHeaderValue("Bearer", token);

    public Task<T> GetAsync<T>(string url) => Send<T>(() => _http.GetAsync(url));
    public Task<T> PostAsync<T>(string url, object? body = null) =>
        Send<T>(() => _http.PostAsync(url, JsonContent.Create(body ?? new { }, body?.GetType() ?? typeof(object), options: Json)));
    public Task<T> PutAsync<T>(string url, object body) =>
        Send<T>(() => _http.PutAsync(url, JsonContent.Create(body, body.GetType(), options: Json)));
    public Task PostAsync(string url, object? body = null) => PostAsync<object?>(url, body);
    public Task DeleteAsync(string url) => Send<object?>(() => _http.DeleteAsync(url));

    public async Task<string> GetTextAsync(string url)
    {
        var r = await Call(() => _http.GetAsync(url));
        return await r.Content.ReadAsStringAsync();
    }

    public async Task<bool> PingAsync()
    {
        try { return (await _http.GetAsync("health")).IsSuccessStatusCode; }
        catch { return false; }
    }

    private async Task<T> Send<T>(Func<Task<HttpResponseMessage>> call)
    {
        var r = await Call(call);
        if (r.StatusCode == HttpStatusCode.NoContent || r.Content.Headers.ContentLength == 0) return default!;
        var text = await r.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default!;
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    private async Task<HttpResponseMessage> Call(Func<Task<HttpResponseMessage>> call)
    {
        HttpResponseMessage r;
        try { r = await call(); }
        catch (HttpRequestException) { throw new ApiException(0, $"Cannot reach the server at {BaseUrl}. Check the internet / server and try again."); }
        catch (TaskCanceledException) { throw new ApiException(0, "The server took too long to answer. Try again."); }

        if (r.IsSuccessStatusCode) return r;
        string message;
        try
        {
            var err = await r.Content.ReadFromJsonAsync<ApiError>(Json);
            message = err?.Detail ?? err?.Title ?? r.ReasonPhrase ?? "Error";
        }
        catch { message = r.ReasonPhrase ?? "Error"; }
        message = r.StatusCode switch
        {
            HttpStatusCode.Unauthorized when _http.DefaultRequestHeaders.Authorization != null => "Your session has expired. Please log in again.",
            HttpStatusCode.Forbidden => "You do not have permission for this.",
            HttpStatusCode.TooManyRequests => "Too many attempts. Wait a minute and try again.",
            _ => message
        };
        if (r.StatusCode == HttpStatusCode.Unauthorized && _http.DefaultRequestHeaders.Authorization != null) SessionExpired?.Invoke();
        throw new ApiException(r.StatusCode, message);
    }

    /// <summary>Downloads a printable page from the server and opens it in the default browser.</summary>
    public async Task OpenPrintAsync(string url, string name)
    {
        var html = await GetTextAsync(url);
        var dir = Path.Combine(Path.GetTempPath(), "MediVista");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir, "*.html").Where(f => File.GetCreationTimeUtc(f) < DateTime.UtcNow.AddDays(-1)))
            try { File.Delete(old); } catch { /* in use */ }
        var safe = string.Concat(name.Where(char.IsLetterOrDigit));
        var file = Path.Combine(dir, $"{safe}-{DateTime.Now:HHmmss}.html");
        await File.WriteAllTextAsync(file, html);
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
    }
}

public class AppConfig
{
    public string ServerUrl { get; set; } = "http://localhost:5080";
    public string? LastUsername { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MediVista", "settings.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* corrupt file: start fresh */ }
        // A server.txt next to the exe lets IT pre-set the online server for every PC.
        var preset = Path.Combine(AppContext.BaseDirectory, "server.txt");
        return File.Exists(preset) ? new AppConfig { ServerUrl = File.ReadAllText(preset).Trim() } : new AppConfig();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

/// <summary>Who is logged in, shared by every screen.</summary>
public static class Session
{
    public static ApiClient Api { get; } = new();
    public static AppConfig Config { get; set; } = AppConfig.Load();
    public static UserDto? User { get; set; }
    public static HospitalSettingDto Hospital { get; set; } = new();

    public static bool Can(string policy) => Policies.Allows(policy, User?.Role);
    public static bool IsDoctor => User?.Role == Roles.Doctor;
}
