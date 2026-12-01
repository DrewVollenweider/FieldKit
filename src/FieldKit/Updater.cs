using FieldKit.Core;
using Velopack;
using Velopack.Sources;

namespace FieldKit;

/// <summary>
/// Keeps FieldKit up to date from the releases of the public FieldKit repository
/// (Velopack). Checks shortly after start and every few hours, downloads a new version
/// in the background, then offers to restart into it. A downloaded update is also applied
/// the next time FieldKit starts. Copies that weren't installed with the FieldKit
/// installer (a bare FieldKit.exe, or a developer build) don't update themselves.
/// </summary>
sealed class Updater : IDisposable
{
    public const string RepoUrl = "https://github.com/DrewVollenweider/FieldKit";

    public string State { get; private set; } = "Checking for updates soon";
    public string? ReadyVersion { get; private set; }
    public bool CanUpdate { get; }
    public event Action<string>? Notice;
    public event Action? Changed;

    private readonly UpdateManager? manager;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 30 * 1000 };
    private VelopackAsset? ready;
    private bool busy;

    public Updater()
    {
        try
        {
            var m = new UpdateManager(new GithubSource(RepoUrl, null, false));
            CanUpdate = m.IsInstalled;
            if (CanUpdate) manager = m;
        }
        catch (Exception e) { Log.Write("Updater unavailable: " + e.Message); }
        if (!CanUpdate) { State = "Updates off: this copy wasn't installed with the FieldKit installer"; return; }
        // First check 30 s after start, then every 6 hours.
        timer.Tick += async (_, _) => { timer.Interval = 6 * 60 * 60 * 1000; await CheckAsync(); };
        timer.Start();
    }

    public async Task CheckAsync(bool userAsked = false)
    {
        if (manager is null || busy) return;
        if (ready is not null) { if (userAsked) Notice?.Invoke($"Version {ReadyVersion} is ready: restart FieldKit to use it."); return; }
        busy = true;
        try
        {
            Set("Checking for updates…");
            var info = await manager.CheckForUpdatesAsync();
            if (info is null) { Set($"Up to date (checked {DateTime.Now:HH:mm})"); if (userAsked) Notice?.Invoke("FieldKit is up to date."); return; }
            var version = info.TargetFullRelease.Version.ToString();
            Set($"Downloading version {version}…");
            await manager.DownloadUpdatesAsync(info);
            ready = info.TargetFullRelease; ReadyVersion = version;
            Set($"Version {version} is ready");
            Notice?.Invoke($"FieldKit {version} is ready. Restart FieldKit to use it (it also updates the next time FieldKit starts).");
        }
        catch (Exception e)
        {
            Log.Write("Update check failed: " + e.Message);
            Set($"Couldn't check for updates (checked {DateTime.Now:HH:mm}); will try again later");
            if (userAsked) Notice?.Invoke("Couldn't reach the update server. FieldKit will try again later.");
        }
        finally { busy = false; }
    }

    /// <summary>Closes FieldKit, installs the downloaded version and starts it again.</summary>
    public void RestartToUpdate()
    {
        if (manager is null || ready is null) return;
        Log.Write($"Restarting into version {ReadyVersion}");
        manager.ApplyUpdatesAndRestart(ready);
    }

    private void Set(string state) { State = state; Changed?.Invoke(); }

    public void Dispose() => timer.Dispose();
}
