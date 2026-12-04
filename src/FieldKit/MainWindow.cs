using System.Diagnostics;
using FieldKit.Core;

namespace FieldKit;

/// <summary>
/// The FieldKit window: four quadrants on a black ground. 01 controls capture and lists this
/// war's stockpile copies; 02 finds where items are and how old that copy is; 03 and 04 are
/// coming features, shown only blurred behind Under Construction tape. Closing it hides it;
/// FieldKit keeps running in the tray.
/// </summary>
sealed class MainWindow : Form
{
    private readonly FieldKitApp app;
    private readonly CopiesQuadrant copies = new();
    private readonly LocatorQuadrant locator = new();
    private readonly Label war = BarLabel(), version = BarLabel(), activity = BarLabel();
    private readonly Label updateState = BarLabel();
    private readonly Button updateButton = Buttons.Make("Restart to update");
    private readonly StatusLight capture = new() { BackColor = Theme.Ground };
    private readonly ToolTip tips = new();
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 15000 };
    private string? selectedKey;

    public MainWindow(FieldKitApp app)
    {
        this.app = app;
        Text = "FieldKit by DrewDidIt";
        using (var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("fieldkit.ico")!) Icon = new Icon(icon);
        BackColor = Theme.Ground; ForeColor = Theme.Ink;
        Font = Theme.Body;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(960), this.S(680));
        Size = new Size(this.S(1180), this.S(820));
        DoubleBuffered = true;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(Theme.Gutter / 2), BackColor = Theme.Ground };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // the bar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 56));  // 01 copies | 02 locator
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 44));  // 03, 04 under construction
        Controls.Add(root);

        root.Controls.Add(Bar(), 0, 0);
        root.SetColumnSpan(root.GetControlFromPosition(0, 0)!, 2);
        root.Controls.Add(copies, 0, 1);
        root.Controls.Add(locator, 1, 1);
        var construction = new ConstructionRow();
        root.Controls.Add(construction, 0, 2);
        root.SetColumnSpan(construction, 2);

        updateButton.Click += (_, _) => app.RestartToUpdate();
        copies.Pause.Click += (_, _) => app.SetPaused(!app.Settings.Paused);
        copies.Sound.Checked = app.Settings.Sound;
        copies.Sound.CheckedChanged += (_, _) => app.SetSound(copies.Sound.Checked);
        copies.Export.Click += (_, _) => Export();
        copies.Folder.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(app.DataFolder) { UseShellExecute = true });
        copies.Clear.Click += (_, _) => ClearWar();
        copies.Phone.LinkClicked += (_, _) => ShowPhone();
        copies.Selected += key => { if (key == selectedKey) return; selectedKey = key; locator.Show(app.Store.All(), selectedKey); };
        locator.ShowAllClicked += () => { selectedKey = null; RefreshAll(); };

        app.Changed += () => { if (IsHandleCreated) BeginInvoke(RefreshAll); };
        refresh.Tick += (_, _) => { RefreshStatus(); copies.Tick(); locator.Tick(); };
        VisibleChanged += (_, _) => { if (Visible) { RefreshAll(); refresh.Start(); } else refresh.Stop(); };
    }

    public static string Title(Stockpile s) => string.IsNullOrEmpty(s.Name) ? s.Type : $"{s.Type} · {s.Name}";

    /// <summary>For the self-test: rows shown in Stockpile copies, and items the locator finds for a search.</summary>
    internal int CopiesShown => copies.Count;
    internal int LocatorFinds(string query) { locator.Search.Text = query; return locator.Count; }

    private Control Bar()
    {
        var bar = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill, BackColor = Theme.Ground, Margin = new Padding(this.S(10), this.S(6), this.S(10), this.S(6)) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var mark = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Ground, Margin = new Padding(0) };
        mark.Controls.Add(new FontText("FieldKit", Theme.Dot, 28, Theme.Ink) { Margin = new Padding(0) });
        var dot = new Panel { Size = new Size(this.S(10), this.S(10)), Margin = new Padding(this.S(2), this.S(20), 0, 0), BackColor = Theme.Ground };
        dot.Paint += (_, e) => { Theme.Smooth(e.Graphics); using var b = new SolidBrush(Theme.Signal); e.Graphics.FillEllipse(b, 0, 0, dot.Width - 1, dot.Height - 1); };
        mark.Controls.Add(dot);
        bar.Controls.Add(mark, 0, 0);

        activity.AutoEllipsis = true; activity.AutoSize = false; activity.Dock = DockStyle.Fill; activity.TextAlign = ContentAlignment.MiddleLeft;
        activity.Margin = new Padding(this.S(24), 0, this.S(12), 0);
        bar.Controls.Add(activity, 1, 0);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Ground, Margin = new Padding(0), Anchor = AnchorStyles.Right };
        updateButton.Visible = false; updateButton.Margin = new Padding(0, this.S(4), this.S(14), 0);
        foreach (var c in new Control[] { updateState, updateButton, war, version }) right.Controls.Add(c);
        capture.Margin = new Padding(this.S(4), this.S(9), 0, 0);
        right.Controls.Add(capture);
        bar.Controls.Add(right, 2, 0);
        return bar;
    }

    private static Label BarLabel() => new() { AutoSize = true, ForeColor = Theme.Muted, BackColor = Theme.Ground, Font = Theme.Small, Margin = new Padding(0, 10, 16, 0) };

    private void RefreshAll() { RefreshStatus(); RefreshQuadrants(); }

    private void RefreshStatus()
    {
        var paused = app.Settings.Paused;
        capture.Set(paused ? "Paused" : "Capturing", paused ? Theme.Aging : Theme.Signal, withHalo: !paused);
        version.Text = $"v{Program.Version}";
        war.Text = app.Store.War is int w ? $"War {w}{(app.War is { } st ? $" · {st.Phase}" : "")}" : "War unknown";
        updateState.Text = app.Updater.ReadyVersion is null ? "" : app.Updater.State;
        updateState.Visible = updateState.Text.Length > 0;
        updateButton.Visible = app.Updater.ReadyVersion is not null;
        if (app.Updater.ReadyVersion is { } v) updateButton.Text = $"Restart to update to {v}";
        activity.Text = app.Activity.FirstOrDefault() ?? "";
        tips.SetToolTip(activity, string.Join(Environment.NewLine, app.Activity.Take(12).Append(
            app.Capture.Ignored > 0 ? $"Other clipboard changes ignored: {app.Capture.Ignored}" : "").Where(t => t.Length > 0)));
    }

    private void RefreshQuadrants()
    {
        var all = app.Store.All();
        if (selectedKey is not null && all.All(e => e.Key != selectedKey)) selectedKey = null;
        copies.Show(all, app.Settings.Paused, selectedKey);
        locator.Show(all, selectedKey);
    }

    public void ShowPhone()
    {
        if (!Visible) app.ShowWindow();
        using var phone = new PhoneWindow(app);
        phone.ShowDialog(this);
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV file|*.csv", FileName = $"fieldkit-stockpiles{(app.Store.War is int w ? $"-war{w}" : "")}.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, app.Store.ExportCsv());
        app.AddActivity($"Exported {app.Store.All().Count} stockpiles to {Path.GetFileName(dialog.FileName)}.");
    }

    private void ClearWar()
    {
        if (MessageBox.Show(this, "Remove every stockpile captured this war from FieldKit? This can't be undone.", "FieldKit",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        app.Store.Clear();
        app.Server.Publish("cleared", app.Status());
        selectedKey = null;
        app.AddActivity("Cleared this war's stockpiles.");
    }
}
