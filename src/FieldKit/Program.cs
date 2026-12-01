using FieldKit.Core;
using Velopack;

namespace FieldKit;

static class Program
{
    public static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DrewDidIt", "FieldKit");

    [STAThread]
    static int Main(string[] args)
    {
        // Must run first: handles install/update/uninstall steps and applies a
        // downloaded update before the app starts.
        VelopackApp.Build().Run();
        var selfTest = Array.IndexOf(args, "--self-test") is var i && i >= 0;
        var folder = selfTest ? Path.Combine(Path.GetTempPath(), "FieldKit-selftest-" + Guid.NewGuid().ToString("N")) : DataFolder;
        Directory.CreateDirectory(folder);
        Log.File = Path.Combine(folder, "fieldkit.log");

        // Any error is written to the log and shown, never a silent disappearance.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Fail(e.Exception, selfTest);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fail(e.ExceptionObject as Exception, selfTest);

        // One FieldKit at a time: a second copy would fight over the clipboard and the port.
        using var single = new Mutex(true, selfTest ? @"Local\DrewDidIt.FieldKit.SelfTest" : @"Local\DrewDidIt.FieldKit", out var first);
        if (!first)
        {
            MessageBox.Show("FieldKit is already running. Look for the FK icon in the system tray (you may need the ^ arrow next to the clock).",
                "FieldKit", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Log.Write($"FieldKit {Version} starting{(selfTest ? " (self-test)" : "")}");
        if (selfTest) return SelfTest.Run(folder, args.ElementAtOrDefault(i + 1));
        Application.Run(new FieldKitApp(folder, showWindow: !args.Contains("--minimized")));
        Log.Write("FieldKit closed");
        return 0;
    }

    public static string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?";

    private static void Fail(Exception? e, bool selfTest)
    {
        Log.Write($"ERROR {e}");
        if (selfTest) { Environment.Exit(3); return; }
        MessageBox.Show($"FieldKit hit an error and may need restarting:\n\n{e?.Message}\n\nDetails are in fieldkit.log in {DataFolder}.",
            "FieldKit", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
