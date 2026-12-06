namespace FieldKit.Readers;

/// <summary>What FieldKit did with one clipboard change.</summary>
public enum ClipboardOutcome
{
    /// <summary>Not a Foxhole stockpile copy. The text is dropped: not stored, logged or sent anywhere.</summary>
    Ignored,
    /// <summary>The same stockpile text as the last copy (Windows can report one copy twice).</summary>
    Repeated,
    /// <summary>Looked like a stockpile copy but couldn't be read. Only the reason is kept, never the text.</summary>
    Unreadable,
    /// <summary>A Foxhole stockpile copy, read.</summary>
    Stockpile,
}

/// <summary>
/// The whole rule FieldKit applies to the clipboard. FieldKit reads the clipboard only when
/// Windows says it changed (<c>ClipboardWatcher</c>), and only text. This decides, from that
/// text alone, whether it is a stockpile copy from Foxhole's map ("Copy" on a stockpile).
/// Anything else is <see cref="ClipboardOutcome.Ignored"/> and the text goes no further.
/// </summary>
public sealed class ClipboardReader
{
    private string? lastStockpileText;

    /// <summary>Clipboard changes that weren't stockpiles. Only counted; their text is never kept.</summary>
    public int Ignored { get; private set; }

    public ClipboardOutcome Read(string? text, out Stockpile? stockpile, out string? problem)
    {
        stockpile = null; problem = null;
        if (!StockpileCsv.LooksLikeStockpile(text)) { Ignored++; return ClipboardOutcome.Ignored; }
        if (text == lastStockpileText) return ClipboardOutcome.Repeated;
        lastStockpileText = text;
        if (!StockpileCsv.TryParse(text, out stockpile, out problem))
        {
            problem ??= "Stockpile could not be read.";
            return ClipboardOutcome.Unreadable;
        }
        return ClipboardOutcome.Stockpile;
    }
}
