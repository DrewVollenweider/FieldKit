using System.Text.Json;

namespace FieldKit;

/// <summary>The few choices FieldKit remembers, stored beside its stockpiles.</summary>
sealed class Settings
{
    public bool Sound { get; set; } = true;
    public bool Paused { get; set; }
    // Which regiment this PC sends stockpiles to (the key itself is kept separately, encrypted).
    public string? RegimentName { get; set; }
    public string? RegimentFaction { get; set; }

    public static Settings Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this));
}
