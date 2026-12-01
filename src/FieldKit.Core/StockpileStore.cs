using System.Text.Json;
using System.Text.Json.Serialization;

namespace FieldKit.Core;

/// <summary>A change in one item between two copies of the same stockpile.</summary>
public sealed record ItemChange(string Item, bool Crated, long Before, long After)
{
    public long Delta => After - Before;
}

/// <summary>The latest copy of one stockpile, with what changed since the copy before it.</summary>
public sealed record StockpileEntry(Stockpile Stockpile, DateTimeOffset CapturedAt, int Copies, IReadOnlyList<ItemChange> Changes)
{
    public string Key => Stockpile.Key;
}

/// <summary>
/// Stockpiles captured during the current war, one entry per stockpile, replaced on each
/// new copy. Saved as JSON on the PC. When the war number changes the old war's file is
/// kept under its own name and a fresh list starts.
/// </summary>
public sealed class StockpileStore
{
    private readonly string folder;
    private readonly object gate = new();
    private Dictionary<string, StockpileEntry> entries = new();
    public int? War { get; private set; }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public StockpileStore(string folder)
    {
        this.folder = folder;
        Directory.CreateDirectory(folder);
        Load();
    }

    private string CurrentFile => Path.Combine(folder, "stockpiles-current.json");

    private sealed record FileModel(int? War, List<StockpileEntry> Entries);

    private void Load()
    {
        try
        {
            if (!File.Exists(CurrentFile)) return;
            var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(CurrentFile), Json);
            if (model is null) return;
            War = model.War;
            entries = model.Entries.ToDictionary(e => e.Key);
        }
        catch (JsonException)
        {
            // A damaged file is set aside, never silently overwritten.
            File.Move(CurrentFile, CurrentFile + $".damaged-{DateTime.UtcNow:yyyyMMddHHmmss}", overwrite: true);
            entries = new();
        }
    }

    private void Save()
    {
        var temp = CurrentFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new FileModel(War, entries.Values.OrderBy(e => e.CapturedAt).ToList()), Json));
        File.Move(temp, CurrentFile, overwrite: true);
    }

    /// <summary>Record the war being played. A different war number archives the old list.</summary>
    public bool SetWar(int war)
    {
        lock (gate)
        {
            if (War == war) return false;
            if (War is int old && entries.Count > 0)
                File.Copy(CurrentFile, Path.Combine(folder, $"stockpiles-war{old}.json"), overwrite: true);
            if (War is not null) entries = new();
            War = war;
            Save();
            return true;
        }
    }

    public StockpileEntry Add(Stockpile stockpile, DateTimeOffset capturedAt)
    {
        lock (gate)
        {
            entries.TryGetValue(stockpile.Key, out var previous);
            var entry = new StockpileEntry(stockpile, capturedAt, (previous?.Copies ?? 0) + 1,
                previous is null ? [] : Compare(previous.Stockpile, stockpile));
            entries[stockpile.Key] = entry;
            Save();
            return entry;
        }
    }

    public IReadOnlyList<StockpileEntry> All()
    {
        lock (gate) return entries.Values.OrderByDescending(e => e.CapturedAt).ToList();
    }

    public void Clear()
    {
        lock (gate) { entries.Clear(); Save(); }
    }

    public static IReadOnlyList<ItemChange> Compare(Stockpile before, Stockpile after)
    {
        static Dictionary<(string, bool), long> Counts(Stockpile s) =>
            s.Items.GroupBy(i => (i.Item, i.Crated)).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var a = Counts(before); var b = Counts(after);
        return a.Keys.Union(b.Keys)
            .Select(k => new ItemChange(k.Item1, k.Item2, a.GetValueOrDefault(k), b.GetValueOrDefault(k)))
            .Where(c => c.Delta != 0)
            .OrderBy(c => c.Item, StringComparer.Ordinal).ThenBy(c => c.Crated)
            .ToList();
    }

    /// <summary>CSV of every captured stockpile, for spreadsheets.</summary>
    public string ExportCsv()
    {
        var sb = new System.Text.StringBuilder("captured_at,hex,town,type,name,x,y,item,crated,quantity\n");
        static string Q(string s) => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var e in All())
            foreach (var i in e.Stockpile.Items)
                sb.Append(string.Join(',', e.CapturedAt.ToString("o"), Q(e.Stockpile.Hex), Q(e.Stockpile.Town), Q(e.Stockpile.Type),
                    Q(e.Stockpile.Name), e.Stockpile.X.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    e.Stockpile.Y.ToString(System.Globalization.CultureInfo.InvariantCulture), Q(i.Item), i.Crated ? "yes" : "no", i.Quantity)).Append('\n');
        return sb.ToString();
    }
}
