using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using FieldKit.Core;

namespace FieldKit;

/// <summary>
/// The FieldKit design system in WinForms terms: colours, the two bundled fonts (Doto for
/// dot-matrix titles and numbers, Anton for the construction tape) and small drawing helpers.
/// </summary>
static class Theme
{
    public static readonly Color
        Ground = Color.Black,                         // surface-000: window and gutters
        Surface = Color.FromArgb(14, 15, 15),         // surface-100: quadrants
        Row = Color.FromArgb(26, 28, 28),             // surface-200: rows, inputs
        Raised = Color.FromArgb(36, 39, 38),          // surface-300: buttons, selected row
        Line = Color.FromArgb(52, 56, 55),
        LineStrong = Color.FromArgb(107, 113, 109),
        Ink = Color.FromArgb(236, 236, 230),
        Muted = Color.FromArgb(160, 166, 160),
        Faint = Color.FromArgb(92, 97, 93),
        Signal = Color.FromArgb(228, 22, 27),         // the DrewDidIt red dot
        SignalInk = Color.FromArgb(255, 107, 107),    // red as text
        Fresh = Color.FromArgb(124, 210, 90),
        Aging = Color.FromArgb(240, 180, 80),
        Stale = Color.FromArgb(255, 107, 107),
        TapeRed = Color.FromArgb(228, 22, 27),
        TapeWhite = Color.FromArgb(244, 244, 239),
        TapeInk = Color.Black;

    public const int Gutter = 6;

    private static readonly PrivateFontCollection fonts = new();
    public static readonly FontFamily Dot = Load("DotoFieldKit-ExtraBold.ttf", "Doto FieldKit") ?? new FontFamily(GenericFontFamilies.Monospace);
    public static readonly FontFamily Block = Load("Anton-Regular.ttf", "Anton") ?? new FontFamily("Impact");

    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font Strong = new("Segoe UI Semibold", 9.75f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Label = new("Segoe UI Semibold", 8f);
    public static readonly Font Mono = new("Consolas", 9.5f);
    public static readonly Font MonoSmall = new("Consolas", 9f);

    /// <summary>Loads a font bundled in the app. The memory stays allocated for the app's lifetime, as GDI+ requires.</summary>
    private static FontFamily? Load(string resource, string family)
    {
        try
        {
            using var stream = typeof(Theme).Assembly.GetManifestResourceStream(resource);
            if (stream is null) return null;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var memory = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            fonts.AddMemoryFont(memory, bytes.Length);
            return fonts.Families.FirstOrDefault(f => f.Name == family);
        }
        catch (Exception e)
        {
            Log.Write($"Font {resource} not loaded: {e.Message}");
            return null;
        }
    }

    public static Bitmap? Image(string resource)
    {
        using var stream = typeof(Theme).Assembly.GetManifestResourceStream(resource);
        return stream is null ? null : new Bitmap(stream);
    }

    public static Color For(Freshness f) => f switch { Freshness.Fresh => Fresh, Freshness.Aging => Aging, _ => Stale };
    public static string Word(Freshness f) => f switch { Freshness.Fresh => "FRESH", Freshness.Aging => "AGING", _ => "STALE" };

    /// <summary>Pixels at 96 DPI to pixels on this control's screen.</summary>
    public static int S(this Control c, float px) => (int)Math.Round(px * c.DeviceDpi / 96f);

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    /// <summary>A dot, then text, left to right; returns the width used.</summary>
    public static int DotAndText(Graphics g, Control c, string text, Font font, Color dot, Color ink, int x, int midY, bool halo = false)
    {
        var size = c.S(8);
        if (halo) using (var h = new SolidBrush(Color.FromArgb(64, dot))) g.FillEllipse(h, x - c.S(3), midY - size / 2 - c.S(3), size + c.S(6), size + c.S(6));
        using (var b = new SolidBrush(dot)) g.FillEllipse(b, x, midY - size / 2, size, size);
        var tx = x + size + c.S(6);
        var textSize = TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, text, font, new Point(tx, midY - textSize.Height / 2), ink, TextFormatFlags.NoPadding);
        return tx - x + textSize.Width;
    }

    public static int MeasureDotAndText(Control c, string text, Font font) =>
        c.S(14) + TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
}

/// <summary>Text in one of the bundled fonts (Doto or Anton). Drawn with GDI+, which can use fonts loaded from memory.</summary>
sealed class FontText : Control
{
    private readonly FontFamily family;
    private readonly float pixels;

    public FontText(string text, FontFamily family, float pixels, Color ink)
    {
        this.family = family; this.pixels = pixels;
        Text = text; ForeColor = ink;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = false;
        AutoSize = true;
        TextChanged += (_, _) => { if (AutoSize) Size = GetPreferredSize(Size.Empty); Invalidate(); };
        DpiChangedAfterParent += (_, _) => { if (AutoSize) Size = GetPreferredSize(Size.Empty); };
    }

    private Font MakeFont() => new(family, this.S(pixels), FontStyle.Regular, GraphicsUnit.Pixel);

    public override Size GetPreferredSize(Size proposed)
    {
        using var g = CreateGraphics();
        using var f = MakeFont();
        var s = g.MeasureString(Text.Length == 0 ? " " : Text, f, PointF.Empty, StringFormat.GenericTypographic);
        return new Size((int)Math.Ceiling(s.Width) + this.S(2), (int)Math.Ceiling(f.GetHeight(g)) + this.S(2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Smooth(e.Graphics);
        using var f = MakeFont();
        using var b = new SolidBrush(ForeColor);
        e.Graphics.DrawString(Text, f, b, new PointF(0, this.S(1)), StringFormat.GenericTypographic);
    }
}

/// <summary>A flat button in the FieldKit style.</summary>
static class Buttons
{
    public static Button Make(string text, bool primary = false) => new()
    {
        Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Theme.Strong, Cursor = Cursors.Hand,
        BackColor = primary ? Theme.Ink : Theme.Raised, ForeColor = primary ? Theme.Surface : Theme.Ink,
        Margin = new Padding(0, 0, 8, 0), Padding = new Padding(8, 3, 8, 3),
        FlatAppearance = { BorderColor = primary ? Theme.Ink : Theme.LineStrong, MouseOverBackColor = primary ? Color.FromArgb(255, 255, 250) : Color.FromArgb(48, 52, 50) }
    };
}
