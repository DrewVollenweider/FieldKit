using System.Text.Json;

namespace FieldKit;

/// <summary>The few choices FieldKit remembers, stored beside its stockpiles.</summary>
sealed class Settings
{
    public bool Sound { get; set; } = true;
    public bool Paused { get; set; }
    /// <summary>FieldKit Mobile may read stockpiles over this PC's home network. Off until the player turns it on.</summary>
    public bool Mobile { get; set; }
    /// <summary>The pairing key shared with FieldKit Mobile through the QR code (base64url). A new one unpairs every phone.</summary>
    public string? MobileKey { get; set; }

    public static Settings Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this));
}
