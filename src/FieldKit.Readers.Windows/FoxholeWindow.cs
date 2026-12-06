using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using FieldKit.Readers.Screen;

namespace FieldKit.Readers.Windows;

/// <summary>
/// The only place FieldKit looks at the screen. It finds Foxhole's game window, and while
/// that window is in front, copies the part of the screen the window covers, the same way a
/// screenshot does. It doesn't read game memory, inject anything into the game, or send it
/// input. Other windows and other screens are never captured: when Foxhole isn't the window
/// in front, <see cref="Capture"/> returns nothing.
/// </summary>
public static class FoxholeWindow
{
    /// <summary>Foxhole's game process (Unreal Engine); "War" is its launcher name on some installs.</summary>
    private static readonly string[] GameProcesses = ["War-Win64-Shipping", "War"];

    /// <summary>Foxhole's main window, or zero when Foxhole isn't running.</summary>
    public static IntPtr Find()
    {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            string name;
            try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            if (!GameProcesses.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
            if (ClientArea(hwnd) is { } r && (long)r.Width * r.Height > bestArea) { best = hwnd; bestArea = (long)r.Width * r.Height; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static bool IsInFront(IntPtr window) => window != IntPtr.Zero && GetForegroundWindow() == window;

    /// <summary>Where the game draws, in screen pixels.</summary>
    public static PixelRect? ClientArea(IntPtr window)
    {
        if (!GetClientRect(window, out var r) || r.Right <= 0 || r.Bottom <= 0) return null;
        var origin = new POINT { X = 0, Y = 0 };
        if (!ClientToScreen(window, ref origin)) return null;
        return new PixelRect(origin.X, origin.Y, r.Right, r.Bottom);
    }

    /// <summary>
    /// A picture of what the Foxhole window shows, if it is the window in front; otherwise
    /// null. The picture stays in memory.
    /// </summary>
    public static ScreenImage? Capture(IntPtr window)
    {
        if (!IsInFront(window) || ClientArea(window) is not { } area) return null;
        using var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
            g.CopyFromScreen(area.Left, area.Top, 0, 0, new Size(area.Width, area.Height), CopyPixelOperation.SourceCopy);
        // Foxhole may have lost focus while the copy was made; then the picture may show something else.
        if (!IsInFront(window)) return null;
        var data = bitmap.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new byte[data.Stride * area.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return new ScreenImage(area.Width, area.Height, pixels, data.Stride);
        }
        finally { bitmap.UnlockBits(data); }
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);
}
