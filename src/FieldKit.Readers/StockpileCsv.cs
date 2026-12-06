using System.Globalization;
using System.Text.RegularExpressions;

namespace FieldKit.Readers;

/// <summary>One item line of a stockpile: name, count, and whether it is counted in crates.</summary>
public sealed record StockpileItem(string Item, long Quantity, bool Crated);

/// <summary>
/// A stockpile as copied from Foxhole's map tooltip ("Copy" button). X and Y are the
/// stockpile's position inside its hex, 0 to 1.
/// </summary>
public sealed record Stockpile(
    string Hex, string Town, string Type, string Name,
    double X, double Y, string ExportedAt, IReadOnlyList<StockpileItem> Items)
{
    /// <summary>Same hex, position, type and name = the same stockpile.
    /// A seaport's public and reserve stockpiles share a position but differ by name.</summary>
    public string Key => string.Join('|', Hex, X.ToString("F6", CultureInfo.InvariantCulture),
        Y.ToString("F6", CultureInfo.InvariantCulture), Type, Name);
}

/// <summary>
/// Reads the CSV text Foxhole puts on the clipboard. Mirrors parseStockpile() in
/// public/games/foxhole-navigator/stockpile.mjs so the app and the Navigator agree.
/// First line: "Hex - Town - Type - Name - X: 0.42 Y: 0.61, exported time";
/// then one "Item name, count" line per item ("(crate)" marks crated items).
/// </summary>
public static partial class StockpileCsv
{
    // Anything bigger is not a stockpile copy; don't even scan it.
    public const int MaxLength = 256 * 1024;

    [GeneratedRegex(@"^(.*?)\s+-\s+X:\s*(-?[\d.]+)\s+Y:\s*(-?[\d.]+),\s*(.+)$")]
    private static partial Regex Header();

    [GeneratedRegex(@"^(.+),\s*(\d+)\s*$")]
    private static partial Regex Row();

    [GeneratedRegex(@"\s+\(crate\)$", RegexOptions.IgnoreCase)]
    private static partial Regex Crate();

    /// <summary>Cheap check used on every clipboard change: does this look like a stockpile CSV?
    /// Anything else is ignored without being stored or logged.</summary>
    public static bool LooksLikeStockpile(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength) return false;
        var first = FirstLine(text);
        var m = Header().Match(first);
        return m.Success && m.Groups[1].Value.Split(" - ").Length >= 3;
    }

    public static bool TryParse(string? text, out Stockpile? stockpile, out string? error)
    {
        stockpile = null; error = null;
        try { stockpile = Parse(text ?? ""); return true; }
        catch (FormatException e) { error = e.Message; return false; }
    }

    public static Stockpile Parse(string text)
    {
        if (text.Length > MaxLength) throw new FormatException("Clipboard text is too large to be a stockpile.");
        var lines = text.Trim().TrimStart('\uFEFF').Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var header = Header().Match(lines.Count > 0 ? lines[0] : "");
        var fields = header.Success ? header.Groups[1].Value.Split(" - ").Select(f => f.Trim()).ToArray() : [];
        if (fields.Length < 3 || fields[0].Length == 0 || fields[2].Length == 0)
            throw new FormatException("Not a stockpile CSV copied from Foxhole.");
        if (!double.TryParse(header.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(header.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            x < 0 || x > 1 || y < 0 || y > 1)
            throw new FormatException("The stockpile's map position is not valid.");
        var items = new List<StockpileItem>();
        foreach (var raw in lines.Skip(1))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var row = Row().Match(line);
            if (!row.Success || !long.TryParse(row.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var qty))
                throw new FormatException($"An item line could not be read: \"{Shorten(line)}\".");
            var display = row.Groups[1].Value.Trim();
            if (display.Length >= 2 && display[0] == '"' && display[^1] == '"') display = display[1..^1].Replace("\"\"", "\"");
            var crated = Crate().IsMatch(display);
            if (qty > 0) items.Add(new StockpileItem(Crate().Replace(display, ""), qty, crated));
        }
        items.Sort((a, b) => string.CompareOrdinal(a.Item, b.Item) is var c && c != 0 ? c : a.Crated.CompareTo(b.Crated));
        return new Stockpile(fields[0], fields[1], fields[2], string.Join(" - ", fields.Skip(3)), x, y, header.Groups[4].Value.Trim(), items);
    }

    private static string FirstLine(string text)
    {
        var t = text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        var end = t.IndexOf('\n');
        return (end < 0 ? t : t[..end]).TrimEnd('\r');
    }

    private static string Shorten(string s) => s.Length > 60 ? s[..60] + "…" : s;
}
