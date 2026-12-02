using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace FieldKit.Core;

/// <summary>
/// Sends captured stockpiles to the player's regiment through the FieldKit Discord bot on
/// drewdidit.com. The player links once with a one-time code from /fieldkit link in their
/// regiment's Discord; the server swaps it for this PC's own key. Only stockpile captures
/// and that key are sent. Captures made while offline are retried.
/// </summary>
public sealed class RegimentLink
{
    public const string DefaultServer = "https://drewdidit.com/api/fieldkit";

    public sealed record State(bool Linked, string? DisplayName, string? Faction);
    public sealed record SendResult(bool Ok, string Message, bool Unlinked = false);

    private readonly HttpClient http;
    private readonly string server;
    private readonly Func<string?> loadKey;
    private readonly Action<string?> saveKey;
    private readonly Queue<(string Csv, DateTimeOffset At)> waiting = new();
    private readonly SemaphoreSlim sending = new(1, 1);

    public State Current { get; private set; }
    public string LastResult { get; private set; } = "";
    public int Waiting => waiting.Count;
    public event Action? Changed;
    /// <summary>A capture was refused by the regiment (for example from the other side's base).</summary>
    public event Action<string>? Refused;

    public RegimentLink(HttpClient http, Func<string?> loadKey, Action<string?> saveKey, State? remembered = null, string? server = null)
    {
        this.http = http; this.loadKey = loadKey; this.saveKey = saveKey;
        this.server = (server ?? DefaultServer).TrimEnd('/');
        Current = loadKey() is null ? new State(false, null, null) : remembered ?? new State(true, null, null);
    }

    /// <summary>Swap a one-time code for this PC's key. Returns an error message, or null when linked.</summary>
    public async Task<string?> LinkAsync(string code, string device, CancellationToken cancel = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(server + "/link", new { code, device }, cancel);
            var body = await Read(response, cancel);
            if (!response.IsSuccessStatusCode || Text(body, "token") is not { } token)
                return Error(body) ?? $"Linking failed ({(int)response.StatusCode}).";
            saveKey(token);
            Current = new State(true, Text(body, "displayName"), Text(body, "faction"));
            LastResult = "Linked";
            Changed?.Invoke();
            _ = FlushAsync(cancel);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return "Couldn't reach drewdidit.com. Check your connection and try again.";
        }
    }

    public async Task UnlinkAsync(CancellationToken cancel = default)
    {
        var key = loadKey();
        if (key is not null)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, server + "/unlink");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using var _ = await http.SendAsync(request, cancel);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { /* forgotten here either way */ }
        }
        Forget("Unlinked");
    }

    /// <summary>Queue a captured stockpile for the regiment and try to send it.</summary>
    public Task SendAsync(string csv, DateTimeOffset capturedAt, CancellationToken cancel = default)
    {
        if (!Current.Linked) return Task.CompletedTask;
        lock (waiting) { waiting.Enqueue((csv, capturedAt)); while (waiting.Count > 50) waiting.Dequeue(); }
        return FlushAsync(cancel);
    }

    /// <summary>Send whatever is waiting (called after each capture and on a timer).</summary>
    public async Task FlushAsync(CancellationToken cancel = default)
    {
        if (!await sending.WaitAsync(0, cancel)) return;
        try
        {
            while (true)
            {
                (string Csv, DateTimeOffset At) next;
                lock (waiting) { if (waiting.Count == 0) return; next = waiting.Peek(); }
                var result = await SendOne(next.Csv, next.At, cancel);
                if (result is null) return; // offline: keep it for later
                lock (waiting) { if (waiting.Count > 0) waiting.Dequeue(); }
                LastResult = result.Message;
                if (result.Unlinked) { Forget(result.Message); return; }
                if (!result.Ok) Refused?.Invoke(result.Message);
                Changed?.Invoke();
            }
        }
        finally { sending.Release(); }
    }

    // null = couldn't reach the server (try again later).
    private async Task<SendResult?> SendOne(string csv, DateTimeOffset at, CancellationToken cancel)
    {
        var key = loadKey();
        if (key is null) return new SendResult(false, "Not linked", Unlinked: true);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, server + "/capture") { Content = JsonContent.Create(new { csv, capturedAt = at.ToUniversalTime().ToString("O") }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await http.SendAsync(request, cancel);
            if ((int)response.StatusCode >= 500) return null;
            var body = await Read(response, cancel);
            if (response.StatusCode is HttpStatusCode.Unauthorized || (body.TryGetProperty("unlinked", out var u) && u.ValueKind == JsonValueKind.True))
                return new SendResult(false, Error(body) ?? "This PC is no longer linked to a regiment.", Unlinked: true);
            if (!response.IsSuccessStatusCode) return new SendResult(false, Error(body) ?? $"Refused ({(int)response.StatusCode})");
            var newer = !body.TryGetProperty("newer", out var n) || n.ValueKind != JsonValueKind.False;
            return new SendResult(true, newer ? $"Sent to the regiment at {DateTime.Now:HH:mm}" : "The regiment already has a newer copy of that stockpile");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private void Forget(string reason)
    {
        saveKey(null);
        lock (waiting) waiting.Clear();
        Current = new State(false, null, null);
        LastResult = reason;
        Changed?.Invoke();
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response, CancellationToken cancel)
    {
        var text = await response.Content.ReadAsStringAsync(cancel);
        try { return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement.Clone(); }
        catch (JsonException) { return JsonDocument.Parse("{}").RootElement.Clone(); }
    }
    private static string? Error(JsonElement body) => Text(body, "error");
    private static string? Text(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
