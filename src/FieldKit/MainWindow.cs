using System.Diagnostics;
using FieldKit.Core;

namespace FieldKit;

/// <summary>
/// The FieldKit window: is capture on, is the Navigator connected, which stockpiles were
/// captured this war and what's in them, and what FieldKit has done lately. Closing it
/// hides it; FieldKit keeps running in the tray.
/// </summary>
sealed class MainWindow : Form
{
    private static readonly Color Back = Color.FromArgb(14, 15, 15), Panel = Color.FromArgb(26, 28, 28),
        Line = Color.FromArgb(52, 56, 55), Ink = Color.FromArgb(236, 236, 230), Quiet = Color.FromArgb(160, 166, 160),
        Red = Color.FromArgb(230, 40, 40), Good = Color.FromArgb(124, 210, 90), Warn = Color.FromArgb(240, 180, 80);

    private readonly FieldKitApp app;
    private readonly Label captureState = new(), navigatorState = new(), warState = new(), regimentState = new();
    private readonly Label regimentDetail = new() { AutoSize = true, ForeColor = Color.FromArgb(160, 166, 160), MaximumSize = new Size(230, 0), Margin = new Padding(0, 2, 0, 0) };
    private readonly Button linkButton = Btn("Link to Discord…");
    private readonly Label updateState = new() { AutoSize = true, ForeColor = Color.FromArgb(160, 166, 160), Margin = new Padding(18, 12, 0, 0) };
    private readonly Button updateButton = Btn("Restart to update");
    private readonly Button pauseButton = Btn("Pause capture"), navigatorButton = Btn("Open the Navigator");
    private readonly CheckBox soundBox = new() { Text = "Sound on capture", AutoSize = true, ForeColor = Ink };
    private readonly ListView piles = List(("Stockpile", 200), ("Place", 220), ("Items", 60), ("Copied", 90));
    private readonly ListView contents = List(("Item", 230), ("Count", 80), ("Change", 80));
    private readonly ListBox activity = new() { BorderStyle = BorderStyle.None, BackColor = Panel, ForeColor = Quiet, IntegralHeight = false };
    private readonly Label contentsTitle = Caption("Select a stockpile to see its contents");
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 1500 };
    private string? selectedKey;

    public MainWindow(FieldKitApp app)
    {
        this.app = app;
        Text = "FieldKit by DrewDidIt";
        using (var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("fieldkit.ico")!) Icon = new Icon(icon);
        BackColor = Back; ForeColor = Ink;
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 560);
        Size = new Size(940, 680);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16), BackColor = Back };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // header
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // status + controls
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 62));    // stockpiles | contents
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 38));    // activity
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // footer
        Controls.Add(root);

        // Header: name, maker, the DrewDidIt red dot.
        var header = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
        header.Controls.Add(new Label { Text = "FieldKit", AutoSize = true, Font = new Font("Segoe UI Semibold", 18f), ForeColor = Ink, Margin = new Padding(0) });
        header.Controls.Add(new Label { Text = "●", AutoSize = true, Font = new Font("Segoe UI", 12f), ForeColor = Red, Margin = new Padding(0, 10, 6, 0) });
        header.Controls.Add(new Label { Text = $"by DrewDidIt · version {Program.Version}", AutoSize = true, ForeColor = Quiet, Margin = new Padding(0, 12, 0, 0) });
        updateButton.Visible = false; updateButton.Margin = new Padding(10, 6, 0, 0);
        header.Controls.Add(updateState); header.Controls.Add(updateButton);
        root.Controls.Add(header);

        // Status cards and the main controls.
        var status = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 0, 0, 12) };
        for (var c = 0; c < 4; c++) status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        status.Controls.Add(Card("Capture", captureState, pauseButton, soundBox), 0, 0);
        status.Controls.Add(Card("Navigator", navigatorState, navigatorButton), 1, 0);
        var export = Btn("Export CSV…"); var folder = Btn("Open data folder"); var clear = Btn("Clear this war…");
        status.Controls.Add(Card("This war", warState, Row(export, folder), clear), 2, 0);
        status.Controls.Add(Card("Regiment", regimentState, regimentDetail, linkButton), 3, 0);
        root.Controls.Add(status);

        // Stockpiles and the selected one's contents.
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0, 0, 0, 10) };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        split.Controls.Add(Section("Stockpiles captured this war", piles), 0, 0);
        split.Controls.Add(Section(contentsTitle, contents), 1, 0);
        root.Controls.Add(split);

        root.Controls.Add(Section("Activity", activity));
        root.Controls.Add(new Label
        {
            AutoSize = true, ForeColor = Quiet, Margin = new Padding(0, 8, 0, 0), MaximumSize = new Size(900, 0),
            Text = "FieldKit keeps only Foxhole stockpile copies; anything else you copy is ignored and never stored. " +
                   "Stockpiles go to your regiment's Discord list only when you link FieldKit to it. " +
                   "It never reads game memory, sends input to the game or draws over it. Not affiliated with or endorsed by Siege Camp."
        });

        updateButton.Click += (_, _) => app.RestartToUpdate();
        linkButton.Click += async (_, _) =>
        {
            if (app.Regiment.Current.Linked)
            {
                if (MessageBox.Show(this, "Stop sending stockpiles to your regiment's Discord list from this PC?", "FieldKit", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    await app.UnlinkRegiment();
            }
            else using (var dialog = new LinkDialog(app)) dialog.ShowDialog(this);
            RefreshStatus();
        };
        pauseButton.Click += (_, _) => app.SetPaused(!app.Settings.Paused);
        soundBox.Checked = app.Settings.Sound;
        soundBox.CheckedChanged += (_, _) => app.SetSound(soundBox.Checked);
        navigatorButton.Click += (_, _) => FieldKitApp.OpenNavigator();
        export.Click += (_, _) => Export();
        folder.Click += (_, _) => Process.Start(new ProcessStartInfo(app.DataFolder) { UseShellExecute = true });
        clear.Click += (_, _) => ClearWar();
        piles.SelectedIndexChanged += (_, _) => { if (piles.SelectedItems.Count > 0) { selectedKey = (string)piles.SelectedItems[0].Tag!; ShowContents(); } };

        app.Changed += () => { if (IsHandleCreated) BeginInvoke(RefreshAll); };
        refresh.Tick += (_, _) => RefreshStatus();
        VisibleChanged += (_, _) => { if (Visible) { RefreshAll(); refresh.Start(); } else refresh.Stop(); };
    }

    public static string Title(Stockpile s) => string.IsNullOrEmpty(s.Name) ? s.Type : $"{s.Type} · {s.Name}";

    private void RefreshAll() { RefreshStatus(); RefreshPiles(); RefreshActivity(); }

    private void RefreshStatus()
    {
        var paused = app.Settings.Paused;
        captureState.Text = paused ? "Paused" : "On: click Copy on a stockpile in game";
        captureState.ForeColor = paused ? Warn : Good;
        pauseButton.Text = paused ? "Resume capture" : "Pause capture";
        var n = app.Server.Connections;
        navigatorState.Text = app.ServerError is not null ? "Link unavailable (see Activity)" : n > 0 ? $"Connected ({n} page{(n == 1 ? "" : "s")})" : "Not open";
        navigatorState.ForeColor = app.ServerError is not null ? Red : n > 0 ? Good : Quiet;
        var count = app.Store.All().Count;
        var r = app.Regiment;
        regimentState.Text = r.Current.Linked ? $"Linked{(r.Current.DisplayName is { Length: > 0 } who ? " as " + who : "")}" : "Not linked";
        regimentState.ForeColor = r.Current.Linked ? Good : Quiet;
        regimentDetail.Text = r.Current.Linked
            ? (r.Current.Faction is { } f ? (f == "colonial" ? "Colonial" : "Warden") + " regiment · " : "") + (r.Waiting > 0 ? $"{r.Waiting} waiting to send" : r.LastResult is { Length: > 0 } last ? last : "Copies go to its Discord list")
            : "Send stockpiles to your regiment's Discord list";
        linkButton.Text = r.Current.Linked ? "Unlink" : "Link to Discord…";
        updateState.Text = app.Updater.State;
        updateState.ForeColor = app.Updater.ReadyVersion is not null ? Good : Quiet;
        updateButton.Visible = app.Updater.ReadyVersion is not null;
        if (app.Updater.ReadyVersion is { } v) updateButton.Text = $"Restart to update to {v}";
        warState.Text = $"{(app.Store.War is int w ? $"War {w}{(app.War is { } st ? $" ({st.Phase})" : "")}" : "War unknown (checking every 5 min)")} · {count} stockpile{(count == 1 ? "" : "s")}";
    }

    private void RefreshPiles()
    {
        var all = app.Store.All();
        piles.BeginUpdate(); piles.Items.Clear();
        foreach (var e in all)
        {
            var s = e.Stockpile;
            var item = new ListViewItem([Title(s), $"{s.Town}, {s.Hex}", s.Items.Count.ToString(), e.CapturedAt.ToLocalTime().ToString("HH:mm")]) { Tag = e.Key };
            if (e.Key == selectedKey) item.Selected = true;
            piles.Items.Add(item);
        }
        piles.EndUpdate();
        if (selectedKey is null && all.Count > 0) selectedKey = all[0].Key;
        ShowContents();
    }

    private void ShowContents()
    {
        var e = app.Store.All().FirstOrDefault(x => x.Key == selectedKey);
        contents.BeginUpdate(); contents.Items.Clear();
        if (e is null) { contentsTitle.Text = "Select a stockpile to see its contents"; contents.EndUpdate(); return; }
        contentsTitle.Text = $"{Title(e.Stockpile)} · {e.Stockpile.Town}";
        var changes = e.Changes.ToDictionary(c => (c.Item, c.Crated), c => c.Delta);
        foreach (var i in e.Stockpile.Items.OrderByDescending(i => i.Quantity))
        {
            changes.TryGetValue((i.Item, i.Crated), out var d);
            contents.Items.Add(new ListViewItem([i.Item + (i.Crated ? " (crates)" : ""), i.Quantity.ToString("N0"), d == 0 ? "" : d.ToString("+#,0;−#,0")]));
        }
        foreach (var c in e.Changes.Where(c => c.After == 0))
            contents.Items.Add(new ListViewItem([c.Item + (c.Crated ? " (crates)" : ""), "0", c.Delta.ToString("+#,0;−#,0")]) { ForeColor = Quiet });
        contents.EndUpdate();
    }

    private void RefreshActivity()
    {
        activity.BeginUpdate(); activity.Items.Clear();
        foreach (var a in app.Activity) activity.Items.Add(a);
        if (app.Capture.Ignored > 0) activity.Items.Add($"Other clipboard changes ignored: {app.Capture.Ignored}");
        activity.EndUpdate();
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

    // Small builders for the dark look.
    private static Button Btn(string text) => new()
    {
        Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 39, 38), ForeColor = Ink,
        Margin = new Padding(0, 6, 8, 0), Padding = new Padding(8, 2, 8, 2), FlatAppearance = { BorderColor = Line }
    };

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Quiet, Font = new Font("Segoe UI Semibold", 9f), Margin = new Padding(0, 0, 0, 4) };

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        row.Controls.AddRange(items);
        return row;
    }

    private static Panel Card(string title, Label state, params Control[] controls)
    {
        state.AutoSize = true; state.Font = new Font("Segoe UI Semibold", 10.5f); state.Margin = new Padding(0, 2, 0, 2);
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, BackColor = Panel, Padding = new Padding(12, 10, 12, 10) };
        stack.Controls.Add(Caption(title.ToUpperInvariant()));
        stack.Controls.Add(state);
        stack.Controls.AddRange(controls);
        var frame = new Panel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 10, 0), BackColor = Panel };
        frame.Controls.Add(stack);
        return frame;
    }

    private static Control Section(object title, Control body)
    {
        var box = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0, 0, 10, 0) };
        box.RowStyles.Add(new RowStyle(SizeType.AutoSize)); box.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        box.Controls.Add(title as Control ?? Caption((string)title), 0, 0);
        body.Dock = DockStyle.Fill;
        box.Controls.Add(body, 0, 1);
        return box;
    }

    private static ListView List(params (string Name, int Width)[] columns)
    {
        var list = new ListView
        {
            View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BackColor = Panel, ForeColor = Ink, BorderStyle = BorderStyle.None
        };
        foreach (var (name, width) in columns) list.Columns.Add(name, width);
        // Dark headers to match the window; rows draw normally.
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) =>
        {
            using var back = new SolidBrush(Color.FromArgb(36, 39, 38));
            e.Graphics.FillRectangle(back, e.Bounds);
            using var line = new Pen(Line);
            e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, list.Font, Rectangle.Inflate(e.Bounds, -6, 0), Quiet,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        list.DrawItem += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) => e.DrawDefault = true;
        return list;
    }
}
