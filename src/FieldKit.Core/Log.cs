namespace FieldKit.Core;

/// <summary>A small text log beside the stockpiles, for diagnosing problems. Never holds
/// clipboard text: only what FieldKit did (started, captured a stockpile, an error).</summary>
public static class Log
{
    private static readonly object gate = new();
    public static string? File { get; set; }

    public static void Write(string message)
    {
        if (File is null) return;
        try
        {
            lock (gate)
            {
                var info = new FileInfo(File);
                if (info.Exists && info.Length > 512 * 1024) System.IO.File.Move(File, File + ".old", overwrite: true);
                System.IO.File.AppendAllText(File, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
