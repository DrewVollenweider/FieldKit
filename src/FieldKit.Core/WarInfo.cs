using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace FieldKit.Core;

/// <summary>The war being played and its phase ("conquest" or "resistance").</summary>
public sealed record WarState(int Number, string Phase, string Source);

/// <summary>
/// The current war, used to start a fresh stockpile list when a new war begins. Asks
/// Foxhole's official public War API first; when that is down (maintenance), falls back
/// to the war tracker on drewdidit.com, which records the same API. Read only, no keys.
/// </summary>
public static class WarInfo
{
    public sealed record War(
        [property: JsonPropertyName("warNumber")] int WarNumber,
        [property: JsonPropertyName("conquestEndTime")] long? ConquestEndTime,
        [property: JsonPropertyName("resistanceStartTime")] long? ResistanceStartTime);
    private sealed record Frame([property: JsonPropertyName("meta")] Meta? Meta);
    private sealed record Meta([property: JsonPropertyName("war")] War? War);

    public const string OfficialUrl = "https://war-service-live.foxholeservices.com/api/worldconquest/war";
    public const string TrackerUrl = "https://drewdidit.com/api/foxhole/frame?shard=able";

    public static WarState? From(War? war, string source) =>
        war is { WarNumber: > 0 } w ? new WarState(w.WarNumber, w.ResistanceStartTime > 0 || w.ConquestEndTime > 0 ? "resistance" : "conquest", source) : null;

    public static async Task<WarState?> CurrentAsync(HttpClient http, CancellationToken cancel = default)
    {
        try { if (From(await http.GetFromJsonAsync<War>(OfficialUrl, cancel), "Foxhole War API") is { } w) return w; }
        catch (Exception) when (!cancel.IsCancellationRequested) { }
        try { return From((await http.GetFromJsonAsync<Frame>(TrackerUrl, cancel))?.Meta?.War, "DrewDidIt war tracker"); }
        catch (Exception) when (!cancel.IsCancellationRequested) { return null; }
    }
}
