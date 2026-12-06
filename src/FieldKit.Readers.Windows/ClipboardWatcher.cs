using System.Runtime.InteropServices;

namespace FieldKit.Readers.Windows;

/// <summary>
/// Asks Windows to say whenever the clipboard changes (AddClipboardFormatListener), using a
/// hidden message-only window. Nothing is read until a change arrives, and then only text.
/// </summary>
public sealed class ClipboardWatcher : NativeWindow, IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private static readonly IntPtr HWND_MESSAGE = new(-3);
    public event Action? Changed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    public ClipboardWatcher()
    {
        CreateHandle(new CreateParams { Parent = HWND_MESSAGE });
        if (!AddClipboardFormatListener(Handle))
            throw new InvalidOperationException("Windows refused the clipboard listener.");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE) Changed?.Invoke();
        base.WndProc(ref m);
    }

    /// <summary>Clipboard text, or null. Another program may hold the clipboard for a moment,
    /// so this retries briefly instead of failing.</summary>
    public static string? ReadText()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (ExternalException) { Thread.Sleep(40); }
        }
        return null;
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero) { RemoveClipboardFormatListener(Handle); DestroyHandle(); }
    }
}
