using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LauncherBar.Core;

public sealed record HarvestAccount(long Id, string Name);

public sealed record HarvestEntry(long Id, string Task, string Project, string Client, double Hours, bool Running, DateTimeOffset Fetched)
{
    public TimeSpan Elapsed(DateTimeOffset now) =>
        TimeSpan.FromHours(Hours) + (Running && now > Fetched ? now - Fetched : TimeSpan.Zero);

    public string Clock(DateTimeOffset now)
    {
        var t = Elapsed(now);
        return $"{(int)t.TotalHours}:{t.Minutes:00}";
    }
}

public sealed class HarvestException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    /// <summary>Set when Harvest asks for a pause because it got too many requests.</summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>The three things the bar needs from Harvest: what's running, stop it, and resume today's last task.</summary>
public sealed class HarvestClient(HttpClient http, string token, long accountId)
{
    private const string Api = "https://api.harvestapp.com/v2/";
    private long? _userId;

    public static async Task<List<HarvestAccount>> GetAccounts(HttpClient http, string token)
    {
        using var doc = await Send(http, HttpMethod.Get, "https://id.getharvest.com/api/v2/accounts", token, null);
        return doc.RootElement.GetProperty("accounts").EnumerateArray()
            .Where(a => a.GetProperty("product").GetString() == "harvest")
            .Select(a => new HarvestAccount(a.GetProperty("id").GetInt64(), a.GetProperty("name").GetString() ?? "Harvest"))
            .ToList();
    }

    /// <summary>The running entry, or else the last one used today. Null means no timer today.</summary>
    public async Task<HarvestEntry?> GetCurrent(DateOnly today)
    {
        if (_userId is null)
        {
            using var me = await Call(HttpMethod.Get, "users/me");
            _userId = me.RootElement.GetProperty("id").GetInt64();
        }
        using (var running = await Call(HttpMethod.Get, $"time_entries?user_id={_userId}&is_running=true"))
            if (Newest(running) is { } r) return r;
        using var todays = await Call(HttpMethod.Get, $"time_entries?user_id={_userId}&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        return Newest(todays);
    }

    /// <summary>The company's own Harvest address, such as https://example.harvestapp.com.</summary>
    public async Task<string?> GetAddress()
    {
        using var doc = await Call(HttpMethod.Get, "company");
        return doc.RootElement.TryGetProperty("base_uri", out var a) ? a.GetString() : null;
    }

    public Task<HarvestEntry> Stop(long id) => Change(id, "stop");
    public Task<HarvestEntry> Restart(long id) => Change(id, "restart");

    private async Task<HarvestEntry> Change(long id, string action)
    {
        using var doc = await Call(HttpMethod.Patch, $"time_entries/{id}/{action}");
        return Read(doc.RootElement);
    }

    private static HarvestEntry? Newest(JsonDocument doc) =>
        doc.RootElement.GetProperty("time_entries").EnumerateArray()
            .Where(e => !(e.TryGetProperty("is_locked", out var l) && l.ValueKind == JsonValueKind.True))
            .OrderByDescending(e => e.GetProperty("updated_at").GetDateTimeOffset())
            .Select(Read).FirstOrDefault();

    private static HarvestEntry Read(JsonElement e) => new(
        e.GetProperty("id").GetInt64(),
        Name(e, "task"), Name(e, "project"), Name(e, "client"),
        e.GetProperty("hours").GetDouble(),
        e.GetProperty("is_running").GetBoolean(),
        DateTimeOffset.UtcNow);

    private static string Name(JsonElement e, string key) =>
        e.TryGetProperty(key, out var o) && o.ValueKind == JsonValueKind.Object ? o.GetProperty("name").GetString() ?? "" : "";

    private Task<JsonDocument> Call(HttpMethod method, string path) => Send(http, method, Api + path, token, accountId);

    private static async Task<JsonDocument> Send(HttpClient http, HttpMethod method, string url, string token, long? account)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd("LauncherBar/1.0");
        if (account is { } id) request.Headers.Add("Harvest-Account-Id", id.ToString());
        using var response = await http.SendAsync(request);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new HarvestException("Harvest didn't accept the token");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var after = response.Headers.RetryAfter;
            var wait = after?.Delta ?? after?.Date - DateTimeOffset.UtcNow ?? TimeSpan.FromSeconds(15);
            throw new HarvestException("Harvest is busy, try again soon", wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
        }
        if (!response.IsSuccessStatusCode)
            throw new HarvestException($"Harvest returned an error ({(int)response.StatusCode})");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
