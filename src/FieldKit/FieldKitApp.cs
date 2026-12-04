using System.Diagnostics;
using System.Media;
using FieldKit.Core;

namespace FieldKit;

/// <summary>
/// FieldKit's services and its two faces: the tray icon and the FieldKit window. Phase 1:
/// when the player clicks Copy on a stockpile in Foxhole, the CSV is captured, stored for
/// the current war and sent to the Navigator page. Nothing is drawn over the game and
/// nothing is sent to the game.
/// </summary>
sealed class FieldKitApp : ApplicationContext
{
    public const string NavigatorUrl = "https://drewdidit.com/games/foxhole-navigator/";

    public string DataFolder { get; }
    public StockpileStore Store { get; }
    public LocalServer Server { get; }
    public Capture Capture { get; }
    public Settings Settings { get; }
    public string? ServerError { get; }
    public List<string> Activity { get; } = new();
    public event Action? Changed;
    public WarState? War { get; private set; }
    public Updater Updater { get; }
    public MobileServer? Mobile { get; private set; }
    public string? MobileError { get; private set; }

    private readonly string settingsFile;
    private readonly NotifyIcon tray;
    private readonly ClipboardWatcher watcher;
    private readonly MainWindow window;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly System.Windows.Forms.Timer warTimer = new() { Interval = 30 * 60 * 1000 };
    private readonly ToolStripMenuItem pauseItem = new("Pause capture") { CheckOnClick = true };
    private readonly ToolStripMenuItem updateItem = new("Restart to update") { Visible = false };
    private bool quitting, toldAboutTray;

    public FieldKitApp(string dataFolder, bool showWindow)
    {
        DataFolder = dataFolder;
        settingsFile = Path.Combine(dataFolder, "settings.json");
        Settings = Settings.Load(settingsFile);
        Store = new StockpileStore(dataFolder);
        Server = new LocalServer(Store, Status);
        try { Server.Start(); Log.Write($"Navigator link listening on {Server.Url}"); }
        catch (Exception e)
        {
            ServerError = $"The Navigator link couldn't start on port {Server.Port}: {e.Message}";
            Log.Write("ERROR " + ServerError);
        }
        Capture = new Capture(Store, Server);
        Capture.Captured += OnCaptured;
        Capture.Rejected += reason => { AddActivity($"A stockpile copy couldn't be read: {reason}"); Balloon("Stockpile not read", reason, ToolTipIcon.Warning); };

        Updater = new Updater();
        Updater.Notice += text => { AddActivity(text); Balloon("FieldKit update", text, ToolTipIcon.Info); };
        Updater.Changed += () => { updateItem.Visible = Updater.ReadyVersion is not null; if (Updater.ReadyVersion is { } v) updateItem.Text = $"Restart to update to {v}"; Changed?.Invoke(); };

        // Build every part before showing anything, so a failure can't leave half an app.
        window = new MainWindow(this);
        window.FormClosing += OnWindowClosing;
        using (var icon = typeof(FieldKitApp).Assembly.GetManifestResourceStream("fieldkit.ico")!)
            tray = new NotifyIcon { Icon = new Icon(icon, SystemInformation.SmallIconSize), Text = "FieldKit by DrewDidIt" };
        tray.ContextMenuStrip = BuildMenu();
        tray.DoubleClick += (_, _) => ShowWindow();
        tray.Visible = true;

        watcher = new ClipboardWatcher();
        watcher.Changed += OnClipboardChanged;

        warTimer.Tick += async (_, _) => await RefreshWar();
        warTimer.Start();
        _ = RefreshWar();

        if (Settings.Mobile) StartMobile();

        AddActivity(ServerError ?? "FieldKit started. Click Copy on any stockpile in Foxhole.");
        if (showWindow) ShowWindow();
        else Balloon("FieldKit is running", "Double-click the FK icon to open it.", ToolTipIcon.Info);
    }

    public object Status() => new
    {
        app = "FieldKit",
        version = Program.Version,
        war = Store.War,
        phase = War?.Phase,
        stockpiles = Store.All().Count,
        paused = Settings.Paused
    };

    public void SetPaused(bool paused)
    {
        if (Settings.Paused == paused) return;
        Settings.Paused = paused; Settings.Save(settingsFile);
        pauseItem.Checked = paused;
        Server.Publish("status", Status());
        AddActivity(paused ? "Capture paused." : "Capture resumed.");
    }

    public void SetSound(bool on) { Settings.Sound = on; Settings.Save(settingsFile); }

    /// <summary>The pairing key, made the first time it's needed.</summary>
    public byte[] MobileKey()
    {
        if (Settings.MobileKey is { } k) try { var bytes = MobileCrypto.FromB64Url(k); if (bytes.Length == MobileCrypto.KeySize) return bytes; } catch (FormatException) { }
        var key = MobileCrypto.NewKey();
        Settings.MobileKey = MobileCrypto.B64Url(key); Settings.Save(settingsFile);
        return key;
    }

    /// <summary>What FieldKit Mobile receives: this war's captured stockpiles.</summary>
    private object MobilePayload() => new { v = 1, pc = Environment.MachineName, war = Store.War, sentAt = DateTimeOffset.Now, stockpiles = Store.All() };

    public void SetMobile(bool on)
    {
        if (Settings.Mobile != on) { Settings.Mobile = on; Settings.Save(settingsFile); }
        if (on) StartMobile(); else StopMobile();
        AddActivity(on ? (MobileError ?? "FieldKit Mobile can now sync on this network.") : "FieldKit Mobile turned off.");
    }

    /// <summary>A new pairing key: phones paired with the old one stop syncing until they scan the new code.</summary>
    public void NewMobileKey()
    {
        Settings.MobileKey = null;
        MobileKey();
        if (Settings.Mobile) { StopMobile(); StartMobile(); }
        AddActivity("New pairing code made. Phones need to scan it again.");
    }

    private bool phoneSeen;

    private void StartMobile()
    {
        if (Mobile is not null) return;
        var server = new MobileServer(MobileKey(), MobilePayload, Environment.MachineName);
        try
        {
            server.Start();
            Mobile = server; MobileError = null;
            var ui = SynchronizationContext.Current;
            server.Synced += () => ui?.Post(_ => { if (Mobile != server) return; if (!phoneSeen) { phoneSeen = true; AddActivity("FieldKit Mobile synced."); } else Changed?.Invoke(); }, null);
            Log.Write($"FieldKit Mobile link listening on port {server.Port}");
        }
        catch (Exception e)
        {
            server.Dispose();
            MobileError = $"FieldKit Mobile couldn't start on port {MobileServer.DefaultPort}: {e.Message}";
            Log.Write("ERROR " + MobileError);
        }
        Changed?.Invoke();
    }

    private void StopMobile()
    {
        Mobile?.Dispose(); Mobile = null; MobileError = null; phoneSeen = false;
        Changed?.Invoke();
    }

    public void AddActivity(string text)
    {
        Activity.Insert(0, $"{DateTime.Now:HH:mm}  {text}");
        if (Activity.Count > 100) Activity.RemoveAt(Activity.Count - 1);
        Log.Write(text);
        Changed?.Invoke();
    }

    private ContextMenuStrip BuildMenu()
    {
        pauseItem.Checked = Settings.Paused;
        pauseItem.CheckedChanged += (_, _) => SetPaused(pauseItem.Checked);
        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("Show FieldKit", null, (_, _) => ShowWindow()) { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
        menu.Items.Add(open);
        menu.Items.Add("Open the Navigator", null, (_, _) => OpenNavigator());
        menu.Items.Add("FieldKit Mobile…", null, (_, _) => window.ShowPhone());
        menu.Items.Add(pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        updateItem.Click += (_, _) => RestartToUpdate();
        menu.Items.Add(updateItem);
        if (Updater.CanUpdate) menu.Items.Add("Check for updates", null, async (_, _) => await Updater.CheckAsync(userAsked: true));
        menu.Items.Add("Quit FieldKit", null, (_, _) => Quit());
        return menu;
    }

    public void ShowWindow()
    {
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    private void OnWindowClosing(object? sender, FormClosingEventArgs e)
    {
        if (quitting || e.CloseReason != CloseReason.UserClosing) return;
        e.Cancel = true;
        window.Hide();
        if (!toldAboutTray)
        {
            toldAboutTray = true;
            Balloon("FieldKit is still running", "It keeps capturing stockpiles from the tray. Double-click the FK icon to open it, or right-click to quit.", ToolTipIcon.Info);
        }
    }

    private void OnClipboardChanged()
    {
        if (Settings.Paused) return;
        Capture.OnClipboardText(ClipboardWatcher.ReadText(), DateTimeOffset.Now);
        Changed?.Invoke();
    }

    private void OnCaptured(StockpileEntry entry)
    {
        var s = entry.Stockpile;
        var change = entry.Copies > 1 ? (entry.Changes.Count == 0 ? " · no change" : $" · {entry.Changes.Count} changed") : "";
        AddActivity($"Captured {MainWindow.Title(s)} at {s.Town}, {s.Hex} · {s.Items.Count} items{change}");
        if (Settings.Sound) SystemSounds.Asterisk.Play();
        if (!window.Visible)
            Balloon($"Captured {MainWindow.Title(s)}", $"{s.Town}, {s.Hex} · {s.Items.Count} items{change}" +
                (Server.Connections == 0 ? "\nOpen the Navigator to see it on the map." : ""), ToolTipIcon.Info);
    }

    private async Task RefreshWar()
    {
        var state = await WarInfo.CurrentAsync(http);
        // Unknown (both sources down, e.g. game maintenance): try again in 5 minutes.
        warTimer.Interval = state is null ? 5 * 60 * 1000 : 30 * 60 * 1000;
        if (state is null) { if (War is null) Changed?.Invoke(); return; }
        var phaseChanged = War?.Phase != state.Phase;
        War = state;
        if (Store.SetWar(state.Number))
            AddActivity($"War {state.Number} ({state.Phase}, from the {state.Source}): stockpile list for this war.");
        else if (phaseChanged) AddActivity($"War {state.Number} is in its {state.Phase} phase (from the {state.Source}).");
        Server.Publish("status", Status());
        Changed?.Invoke();
    }

    public void Balloon(string title, string text, ToolTipIcon icon) =>
        tray?.ShowBalloonTip(4000, title, text.Length > 250 ? text[..249] + "…" : text, icon);

    public static void OpenNavigator() => Process.Start(new ProcessStartInfo(NavigatorUrl) { UseShellExecute = true });

    public void RestartToUpdate()
    {
        // Stop listening and watching first so the new version can start cleanly.
        quitting = true;
        tray.Visible = false;
        watcher.Dispose();
        Server.Dispose();
        Mobile?.Dispose();
        Updater.RestartToUpdate();
    }

    public void Quit()
    {
        quitting = true;
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        quitting = true;
        tray.Visible = false;
        watcher.Dispose();
        Server.Dispose();
        Mobile?.Dispose();
        warTimer.Dispose();
        Updater.Dispose();
        window.Dispose();
        tray.Dispose();
        base.ExitThreadCore();
    }
}
