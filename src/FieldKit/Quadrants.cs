using System.Drawing.Drawing2D;
using FieldKit.Core;

namespace FieldKit;

/// <summary>A dot and a word: "Capturing", "Paused", "4 stockpiles tracked".</summary>
sealed class StatusLight : Control
{
    private Color dot = Theme.Faint;
    private bool halo;

    public StatusLight()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Font = Theme.Small; ForeColor = Theme.Muted; BackColor = Theme.Surface; TabStop = false;
        Margin = new Padding(0);
    }

    public void Set(string text, Color dotColor, bool withHalo = false)
    {
        dot = dotColor; halo = withHalo; Text = text;
        Size = new Size(Theme.MeasureDotAndText(this, text, Font) + this.S(6), this.S(20));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Smooth(e.Graphics);
        Theme.DotAndText(e.Graphics, this, Text, Font, dot, ForeColor, this.S(3), Height / 2, halo);
    }
}

/// <summary>A caption over a dot-matrix number.</summary>
sealed class Stat : FlowLayoutPanel
{
    private readonly FontText value;

    public Stat(string caption, float pixels = 32)
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true;
        Margin = new Padding(0, 0, 24, 0); BackColor = Theme.Surface;
        Controls.Add(new Label { Text = caption.ToUpperInvariant(), AutoSize = true, Font = Theme.Label, ForeColor = Theme.Muted, Margin = new Padding(0) });
        value = new FontText("0", Theme.Dot, pixels, Theme.Ink) { Margin = new Padding(0, 2, 0, 0) };
        Controls.Add(value);
    }

    public string Value { get => value.Text; set => this.value.Text = value; }
}

/// <summary>
/// The shell every quadrant uses: a rounded panel with a two-digit index, a dot-matrix
/// title and a tool slot on the right, then the body rows.
/// </summary>
class Quadrant : Panel
{
    protected readonly TableLayoutPanel Body;
    protected readonly Control? Tools;

    public Quadrant(string index, string title, Control? tools)
    {
        Tools = tools;
        DoubleBuffered = true;
        BackColor = Theme.Ground;
        Dock = DockStyle.Fill;
        Margin = new Padding(Theme.Gutter / 2);
        Padding = new Padding(16, 14, 16, 16);

        Body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Surface, Margin = new Padding(0), Padding = new Padding(0) };
        Body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var head = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 0, 0, 10) };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.Controls.Add(new FontText(index, Theme.Dot, 14, Theme.Muted) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 10, 0) }, 0, 0);
        head.Controls.Add(new FontText(title.ToUpperInvariant(), Theme.Dot, 22, Theme.Ink) { Anchor = AnchorStyles.Left, Margin = new Padding(0) }, 1, 0);
        if (tools is not null) { tools.Anchor = AnchorStyles.Right; head.Controls.Add(tools, 2, 0); }
        AddRow(head, SizeType.AutoSize);
        Controls.Add(Body);
    }

    protected void AddRow(Control c, SizeType size = SizeType.AutoSize, float percent = 0)
    {
        Body.RowStyles.Add(size == SizeType.Percent ? new RowStyle(SizeType.Percent, percent) : new RowStyle(size));
        c.Dock = c.Dock == DockStyle.None && size == SizeType.Percent ? DockStyle.Fill : c.Dock;
        Body.Controls.Add(c, 0, Body.RowStyles.Count - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Smooth(e.Graphics);
        e.Graphics.Clear(Theme.Ground);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.Rounded(r, this.S(14));
        using var fill = new SolidBrush(Theme.Surface);
        using var line = new Pen(Theme.Line);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(line, path);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected static FlowLayoutPanel Flow(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 0, 0, 10) };
        row.Controls.AddRange(items);
        return row;
    }

    protected static ListBox List(DrawMode mode)
    {
        var list = new ListBox
        {
            DrawMode = mode, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Ink,
            IntegralHeight = false, Dock = DockStyle.Fill, Margin = new Padding(0)
        };
        // Rows are drawn right-aligned, so a resize must repaint every row, not only the newly
        // exposed strip (otherwise stretching the window leaves smeared copies behind).
        list.Resize += (_, _) => list.Invalidate();
        return list;
    }

    /// <summary>The age of a copy: dot, FRESH/AGING/STALE, "14m ago". Drawn right-aligned ending at <paramref name="right"/>; returns its left edge.</summary>
    protected static int DrawAge(Graphics g, Control c, TimeSpan age, int right, int midY)
    {
        var f = Age.Of(age);
        var word = Theme.Word(f); var ago = Age.Ago(age);
        var color = Theme.For(f);
        var wordW = TextRenderer.MeasureText(g, word, Theme.Label, Size.Empty, TextFormatFlags.NoPadding).Width;
        var agoW = TextRenderer.MeasureText(g, ago, Theme.MonoSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
        var dot = c.S(8); var gap = c.S(6);
        var left = right - (dot + gap + wordW + gap + agoW);
        using (var b = new SolidBrush(color)) g.FillEllipse(b, left, midY - dot / 2, dot, dot);
        var wordH = TextRenderer.MeasureText(g, word, Theme.Label, Size.Empty, TextFormatFlags.NoPadding).Height;
        TextRenderer.DrawText(g, word, Theme.Label, new Point(left + dot + gap, midY - wordH / 2), color, TextFormatFlags.NoPadding);
        var agoH = TextRenderer.MeasureText(g, ago, Theme.MonoSmall, Size.Empty, TextFormatFlags.NoPadding).Height;
        TextRenderer.DrawText(g, ago, Theme.MonoSmall, new Point(right - agoW, midY - agoH / 2), color, TextFormatFlags.NoPadding);
        return left;
    }

    protected static void DrawRowBack(Graphics g, Control c, Rectangle bounds, bool selected, bool fresh)
    {
        using (var clear = new SolidBrush(Theme.Surface)) g.FillRectangle(clear, bounds);
        var r = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1.5f, bounds.Height - c.S(4) - 1f);
        using var path = Theme.Rounded(r, c.S(8));
        using var fill = new SolidBrush(selected ? Theme.Raised : Theme.Row);
        g.FillPath(fill, path);
        if (fresh || selected)
        {
            using var pen = new Pen(fresh ? Theme.Signal : Theme.LineStrong);
            g.DrawPath(pen, path);
        }
    }

    protected static void Write(Graphics g, string text, Font font, Color color, int x, int y, int maxWidth) =>
        TextRenderer.DrawText(g, text, font, new Rectangle(x, y, Math.Max(0, maxWidth), font.Height + 2), color,
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
}

/// <summary>01: controls capture and lists every stockpile copied this war, newest first.</summary>
sealed class CopiesQuadrant : Quadrant
{
    public readonly StatusLight State;
    public readonly Button Pause = Buttons.Make("Pause capture", primary: true), Export = Buttons.Make("Export CSV…"), Clear = Buttons.Make("Clear this war…");
    public readonly CheckBox Sound = new() { Text = "Sound on capture", AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Small, Margin = new Padding(0, 2, 16, 0) };
    public readonly LinkLabel Folder = new() { Text = "Open data folder", AutoSize = true, Font = Theme.Small, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Ink, Margin = new Padding(0, 3, 16, 0) };
    public readonly LinkLabel Phone = new() { Text = "FieldKit Mobile…", AutoSize = true, Font = Theme.Small, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Ink, Margin = new Padding(0, 3, 0, 0) };
    public readonly ListBox Piles = List(DrawMode.OwnerDrawVariable);
    private readonly Stat stockpiles = new("Stockpiles"), copies = new("Copies this war"), last = new("Last capture", 22);
    private readonly Label empty = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body, Margin = new Padding(0, 4, 0, 8), Text = "Open a stockpile on the map in Foxhole and click Copy." };

    public event Action<string?>? Selected;
    private IReadOnlyList<StockpileEntry> shown = [];

    public CopiesQuadrant() : base("01", "Stockpile copies", new StatusLight())
    {
        State = (StatusLight)Tools!;
        AddRow(Flow(stockpiles, copies, last));
        AddRow(Flow(Pause, Export, Clear));
        var options = Flow(Sound, Folder, Phone); options.Margin = new Padding(0, 0, 0, 8);
        AddRow(options);
        AddRow(empty);
        AddRow(Piles, SizeType.Percent, 100);
        AddRow(new Label
        {
            AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 6, 0, 0),
            Text = "FieldKit keeps only Foxhole stockpile copies. Anything else you copy is ignored and never stored."
        });

        Piles.MeasureItem += (_, e) =>
        {
            var entry = e.Index >= 0 && e.Index < shown.Count ? shown[e.Index] : null;
            e.ItemHeight = this.S(entry is { Changes.Count: > 0 } ? 66 : 50);
        };
        Piles.DrawItem += DrawPile;
        Piles.SelectedIndexChanged += (_, _) => Selected?.Invoke(Piles.SelectedIndex >= 0 && Piles.SelectedIndex < shown.Count ? shown[Piles.SelectedIndex].Key : null);
    }

    public int Count => shown.Count;

    public void Show(IReadOnlyList<StockpileEntry> entries, bool paused, string? selectedKey)
    {
        State.Set(paused ? "Paused" : "Capturing", paused ? Theme.Aging : Theme.Signal, withHalo: !paused);
        Pause.Text = paused ? "Resume capture" : "Pause capture";
        stockpiles.Value = entries.Count.ToString("N0");
        copies.Value = entries.Sum(e => e.Copies).ToString("N0");
        last.Value = entries.Count == 0 ? "none yet" : Age.Ago(DateTimeOffset.Now - entries[0].CapturedAt);
        empty.Visible = entries.Count == 0;

        var same = entries.Count == shown.Count && entries.Zip(shown).All(p => p.First.Key == p.Second.Key && p.First.CapturedAt == p.Second.CapturedAt);
        shown = entries;
        if (!same)
        {
            Piles.BeginUpdate();
            Piles.Items.Clear();
            foreach (var e in entries) Piles.Items.Add(e.Key);
            Piles.EndUpdate();
        }
        var index = selectedKey is null ? -1 : entries.ToList().FindIndex(e => e.Key == selectedKey);
        if (Piles.SelectedIndex != index) Piles.SelectedIndex = index;
        Piles.Invalidate();
    }

    public void Tick()
    {
        if (shown.Count > 0) last.Value = Age.Ago(DateTimeOffset.Now - shown[0].CapturedAt);
        Piles.Invalidate();
    }

    private void DrawPile(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= shown.Count) return;
        var g = e.Graphics; Theme.Smooth(g);
        var entry = shown[e.Index]; var s = entry.Stockpile;
        var age = DateTimeOffset.Now - entry.CapturedAt;
        var b = e.Bounds;
        DrawRowBack(g, this, b, (e.State & DrawItemState.Selected) != 0, age < TimeSpan.FromMinutes(2));

        var pad = this.S(12);
        var right = b.Right - pad;
        var mid = b.Y + this.S(23);
        var ageLeft = DrawAge(g, this, age, right, mid);
        var copiesText = $"×{entry.Copies}";
        var cw = TextRenderer.MeasureText(g, copiesText, Theme.Mono, Size.Empty, TextFormatFlags.NoPadding);
        var copiesLeft = ageLeft - this.S(14) - cw.Width;
        TextRenderer.DrawText(g, copiesText, Theme.Mono, new Point(copiesLeft, mid - cw.Height / 2), Theme.Ink, TextFormatFlags.NoPadding);

        var x = b.X + pad; var width = copiesLeft - this.S(12) - x;
        Write(g, MainWindow.Title(s), Theme.Strong, Theme.Ink, x, b.Y + this.S(7), width);
        Write(g, $"{s.Town}, {s.Hex}", Theme.Small, Theme.Muted, x, b.Y + this.S(26), width);
        if (entry.Changes.Count > 0)
        {
            var dx = x; var y = b.Y + this.S(44);
            foreach (var c in entry.Changes.OrderByDescending(c => Math.Abs(c.Delta)).Take(3))
            {
                var t = $"{(c.Delta > 0 ? "+" : "−")}{Math.Abs(c.Delta):N0} {c.Item}{(c.Crated ? " (crates)" : "")}";
                var w = TextRenderer.MeasureText(g, t, Theme.MonoSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (dx + w > b.Right - pad) break;
                TextRenderer.DrawText(g, t, Theme.MonoSmall, new Point(dx, y), c.Delta > 0 ? Theme.Fresh : Theme.SignalInk, TextFormatFlags.NoPadding);
                dx += w + this.S(14);
            }
        }
    }
}

/// <summary>02: search the captured stockpiles for an item: where it is, how many, how old that copy is.</summary>
sealed class LocatorQuadrant : Quadrant
{
    public readonly TextBox Search = new()
    {
        BorderStyle = BorderStyle.None, BackColor = Theme.Row, ForeColor = Theme.Ink, Font = Theme.Body,
        PlaceholderText = "Basic Materials, 7.62mm, Soldier Supplies…", Dock = DockStyle.Fill, Margin = new Padding(0)
    };
    public readonly ListBox Hits = List(DrawMode.OwnerDrawFixed);
    private readonly StatusLight tracked;
    private readonly Stat onHand = new("On hand"), locations = new("Locations");
    private readonly Label scope = new() { AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Small, Margin = new Padding(0, 2, 10, 0) };
    private readonly LinkLabel showAll = new() { Text = "Show all stockpiles", AutoSize = true, Font = Theme.Small, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Ink, Margin = new Padding(0, 2, 0, 0) };
    private readonly FlowLayoutPanel scopeRow;
    private readonly Label empty = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body, Margin = new Padding(0, 4, 0, 8) };

    private IReadOnlyList<StockpileEntry> entries = [];
    private IReadOnlyList<ItemLocation> hits = [];
    public string? StockpileKey { get; private set; }
    public event Action? ShowAllClicked;

    public LocatorQuadrant() : base("02", "Item locator", new StatusLight())
    {
        tracked = (StatusLight)Tools!;
        AddRow(new Label { Text = "FIND AN ITEM", AutoSize = true, Font = Theme.Label, ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 4) });
        var box = new Panel { Height = this.S(34), Dock = DockStyle.Top, BackColor = Theme.Row, Padding = new Padding(this.S(10), this.S(8), this.S(10), this.S(6)), Margin = new Padding(0, 0, 0, 10) };
        box.Paint += (_, e) => { using var pen = new Pen(Theme.LineStrong); e.Graphics.DrawRectangle(pen, 0, 0, box.Width - 1, box.Height - 1); };
        box.Resize += (_, _) => box.Invalidate();
        box.Controls.Add(Search);
        AddRow(box);
        scopeRow = Flow(scope, showAll); scopeRow.Margin = new Padding(0, 0, 0, 6);
        AddRow(scopeRow);
        AddRow(Flow(onHand, locations));
        AddRow(empty);
        AddRow(Hits, SizeType.Percent, 100);

        Hits.ItemHeight = this.S(54);
        Hits.DrawItem += DrawHit;
        Search.TextChanged += (_, _) => Apply();
        showAll.LinkClicked += (_, _) => ShowAllClicked?.Invoke();
        Search.AccessibleName = "Find an item";
    }

    public int Count => hits.Count;

    public void Show(IReadOnlyList<StockpileEntry> all, string? stockpileKey)
    {
        entries = all;
        StockpileKey = all.Any(e => e.Key == stockpileKey) ? stockpileKey : null;
        tracked.Set($"{all.Count} stockpile{(all.Count == 1 ? "" : "s")} tracked", all.Count > 0 ? Theme.Fresh : Theme.Faint);
        Apply();
    }

    private void Apply()
    {
        hits = Locator.Find(entries, Search.Text, StockpileKey);
        var scoped = entries.FirstOrDefault(e => e.Key == StockpileKey);
        scopeRow.Visible = scoped is not null;
        if (scoped is not null) scope.Text = $"In {MainWindow.Title(scoped.Stockpile)}, {scoped.Stockpile.Town}";
        onHand.Value = hits.Sum(h => h.Item.Quantity).ToString("N0");
        locations.Value = hits.Select(h => h.Entry.Key).Distinct().Count().ToString("N0");
        empty.Text = entries.Count == 0 ? "Items show up here once you copy a stockpile." : "No captured stockpile has that item.";
        empty.Visible = hits.Count == 0;
        Hits.BeginUpdate();
        Hits.Items.Clear();
        for (var i = 0; i < hits.Count; i++) Hits.Items.Add(i);
        Hits.EndUpdate();
    }

    public void Tick() => Hits.Invalidate();

    private void DrawHit(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= hits.Count) return;
        var g = e.Graphics; Theme.Smooth(g);
        var (item, entry) = hits[e.Index];
        var b = e.Bounds;
        DrawRowBack(g, this, b, (e.State & DrawItemState.Selected) != 0, false);
        var pad = this.S(12); var right = b.Right - pad;

        var qty = item.Quantity.ToString("N0");
        var qs = TextRenderer.MeasureText(g, qty, Theme.Mono, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, qty, Theme.Mono, new Point(right - qs.Width, b.Y + this.S(7)), Theme.Ink, TextFormatFlags.NoPadding);
        var ageLeft = DrawAge(g, this, DateTimeOffset.Now - entry.CapturedAt, right, b.Y + this.S(33));
        var x = b.X + pad; var width = Math.Min(ageLeft, right - qs.Width) - this.S(12) - x;

        var nameW = Math.Min(width, TextRenderer.MeasureText(g, item.Item, Theme.Strong, Size.Empty, TextFormatFlags.NoPadding).Width);
        Write(g, item.Item, Theme.Strong, Theme.Ink, x, b.Y + this.S(7), width);
        if (item.Crated && nameW + this.S(70) < width)
        {
            var tag = new Rectangle(x + nameW + this.S(8), b.Y + this.S(9), this.S(56), this.S(16));
            using var path = Theme.Rounded(tag, this.S(4));
            using var pen = new Pen(Theme.LineStrong);
            g.DrawPath(pen, path);
            TextRenderer.DrawText(g, "CRATED", Theme.Label, tag, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        Write(g, $"{MainWindow.Title(entry.Stockpile)} · {entry.Stockpile.Town}, {entry.Stockpile.Hex}", Theme.Small, Theme.Muted, x, b.Y + this.S(27), width);
    }
}

/// <summary>
/// 03 and 04: features that are coming, shown only as pre-blurred images (never the clear
/// word or logo) behind one band of Under Construction tape. Nothing here can be used.
/// </summary>
sealed class ConstructionRow : Control
{
    private static readonly Bitmap? Navigator = Theme.Image("navigator-blurred.png");
    private static readonly Bitmap? RegimentHq = Theme.Image("regimenthq-blurred.png");
    internal static bool TeasersLoaded => Navigator is not null && RegimentHq is not null;

    public ConstructionRow()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Ground; Dock = DockStyle.Fill; Margin = new Padding(0); TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Under construction: more features are coming to FieldKit";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Theme.Ground);
        var half = (Width - Theme.Gutter) / 2f;
        var inset = Theme.Gutter / 2f;
        Panel(g, new RectangleF(inset, inset, half - inset, Height - 2 * inset), Navigator, 490, 0.36f);
        Panel(g, new RectangleF(half + Theme.Gutter, inset, Width - half - Theme.Gutter - inset, Height - 2 * inset), RegimentHq, 540, 0.27f);
        Tape(g);
    }

    private void Panel(Graphics g, RectangleF r, Bitmap? image, float width, float centreY)
    {
        using (var path = Theme.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), this.S(14)))
        using (var fill = new SolidBrush(Theme.Surface))
        using (var line = new Pen(Theme.Line))
        {
            g.FillPath(fill, path);
            g.DrawPath(line, path);
        }
        if (image is null) return;
        var w = Math.Min(this.S(width), r.Width * 0.9f);
        var h = w * image.Height / image.Width;
        g.DrawImage(image, r.X + (r.Width - w) / 2, r.Y + r.Height * centreY - h / 2, w, h);
    }

    private void Tape(Graphics g)
    {
        var state = g.Save();
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.RotateTransform(-6);
        var length = (float)Math.Sqrt(Width * Width + Height * Height) + this.S(40);
        var height = this.S(76); var edge = this.S(14); var pitch = this.S(28);
        var band = new RectangleF(-length / 2, -height / 2f, length, height);

        using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillRectangle(shadow, band.X, band.Y + this.S(3), band.Width, band.Height);
        using (var white = new SolidBrush(Theme.TapeWhite)) g.FillRectangle(white, band);
        using (var red = new SolidBrush(Theme.TapeRed))
        {
            foreach (var y in new[] { band.Top, band.Bottom - edge })
            {
                var clip = g.Clip;
                g.SetClip(new RectangleF(band.X, y, band.Width, edge), CombineMode.Intersect);
                for (var x = band.X - pitch; x < band.Right + pitch; x += pitch)
                    g.FillPolygon(red, [new PointF(x, y + edge), new PointF(x + edge, y), new PointF(x + pitch / 2f + edge, y), new PointF(x + pitch / 2f, y + edge)]);
                g.Clip = clip;
            }

            using var font = new Font(Theme.Block, this.S(34), FontStyle.Regular, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Theme.TapeInk);
            const string words = "UNDER CONSTRUCTION";
            var size = g.MeasureString(words, font, PointF.Empty, StringFormat.GenericTypographic);
            var gap = this.S(28); var dot = this.S(10);
            var unit = size.Width + gap + dot + gap;
            var textY = -size.Height / 2f;
            for (var x = -size.Width / 2f - unit * (int)Math.Ceiling(length / 2 / unit); x < length / 2; x += unit)
            {
                g.DrawString(words, font, ink, x, textY, StringFormat.GenericTypographic);
                g.FillEllipse(red, x + size.Width + gap, -dot / 2f, dot, dot);
            }
        }
        g.Restore(state);
    }
}
