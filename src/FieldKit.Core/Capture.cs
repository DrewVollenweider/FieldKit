namespace FieldKit.Core;

/// <summary>
/// What happens when the clipboard changes: keep it only if it is a Foxhole stockpile
/// CSV, store it, and tell connected pages. Text that isn't a stockpile is dropped
/// without being stored, logged or sent anywhere.
/// </summary>
public sealed class Capture(StockpileStore store, LocalServer? server)
{
    public event Action<StockpileEntry>? Captured;
    public event Action<string>? Rejected;
    /// <summary>The stockpile CSV as copied, for sending to the player's regiment.</summary>
    public event Action<string, DateTimeOffset>? CapturedCsv;
    private string? lastText;
    /// <summary>Clipboard changes that weren't stockpiles. Only counted; their text is never kept.</summary>
    public int Ignored { get; private set; }

    public StockpileEntry? OnClipboardText(string? text, DateTimeOffset now)
    {
        if (!StockpileCsv.LooksLikeStockpile(text)) { Ignored++; return null; }
        // Windows can report the same copy more than once.
        if (text == lastText) return null;
        lastText = text;
        if (!StockpileCsv.TryParse(text, out var stockpile, out var error))
        {
            Rejected?.Invoke(error ?? "Stockpile could not be read.");
            return null;
        }
        var entry = store.Add(stockpile!, now);
        server?.Publish("stockpile", entry);
        Captured?.Invoke(entry);
        CapturedCsv?.Invoke(text!, now);
        return entry;
    }
}
