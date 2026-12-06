using System.Runtime.InteropServices;
using FieldKit.Core;

namespace FieldKit;

/// <summary>
/// "FieldKit.exe --self-test result.txt": starts the real app (tray, window, clipboard
/// listener, Navigator link) with a throwaway data folder, checks each part, writes the
/// results and quits. Exit code 0 = everything checked passed. Run by the Windows build.
/// </summary>
static class SelfTest
{
    const string Sample = "Westgate - Holdfast - Storage Depot - Public - X: 0.31 Y: 0.42, self-test\nBasic Materials,4800\nShirts (crate),30";

    public static int Run(string folder, string? output)
    {
        var lines = new List<string> { $"FieldKit {Program.Version} self-test, {DateTimeOffset.Now:u}" };
        var code = 2;
        var app = new FieldKitApp(folder, showWindow: true);
        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            try { code = await Checks(app, lines, output) ? 0 : 1; }
            catch (Exception e) { lines.Add("FAIL unexpected error: " + e); code = 1; }
            finally
            {
                File.WriteAllLines(output ?? Path.Combine(folder, "selftest.txt"), lines);
                app.Quit();
            }
        };
        timer.Start();
        Application.Run(app);
        return code;
    }

    static async Task<bool> Checks(FieldKitApp app, List<string> lines, string? output)
    {
        var ok = true;
        void Check(bool pass, string what) { lines.Add($"{(pass ? "PASS" : "FAIL")} {what}"); ok &= pass; }

        Check(Application.OpenForms.OfType<MainWindow>().Any(f => f.Visible), "window opens and stays open");
        Check(app.ServerError is null, "Navigator link started" + (app.ServerError is null ? "" : ": " + app.ServerError));

        using var http = new HttpClient { BaseAddress = new Uri(app.Server.Url + "/"), Timeout = TimeSpan.FromSeconds(5) };
        var status = await http.GetAsync("status");
        Check(status.IsSuccessStatusCode && (await status.Content.ReadAsStringAsync()).Contains("FieldKit"), "status answers on " + app.Server.Url);

        // The clipboard listener: put a stockpile on the clipboard and wait for the capture.
        var clipboardReady = true;
        try { Clipboard.SetText(Sample); }
        catch (ExternalException e) { clipboardReady = false; lines.Add("SKIP clipboard unavailable on this machine: " + e.Message); }
        if (clipboardReady)
        {
            for (var i = 0; i < 25 && app.Store.All().Count == 0; i++) await Task.Delay(200);
            Check(app.Store.All().Count == 1, "a copied stockpile is captured from the clipboard");
            Clipboard.SetText("not a stockpile");
            await Task.Delay(500);
            Check(app.Store.All().Count == 1 && app.Capture.Ignored >= 1, "other clipboard text is ignored");
        }
        else app.Capture.OnClipboardText(Sample, DateTimeOffset.Now);

        // The four-quadrant window: the copy shows up in 01, the item locator finds it in 02,
        // the bundled fonts and the blurred teasers for 03 and 04 load.
        var window = Application.OpenForms.OfType<MainWindow>().First();
        for (var i = 0; i < 20 && window.CopiesShown == 0; i++) await Task.Delay(100);
        Check(window.CopiesShown == 1, "the copy appears in Stockpile copies");
        Check(window.LocatorFinds("basic") == 1 && window.LocatorFinds("no such item") == 0, "the item locator finds Basic Materials");
        window.LocatorFinds("");
        Check(Theme.Dot.Name == "Doto FieldKit" && Theme.Block.Name == "Anton", $"bundled fonts load ({Theme.Dot.Name}, {Theme.Block.Name})");
        Check(ConstructionRow.TeasersLoaded, "the blurred teasers load");
        // FieldKit Mobile: off by default; once on, a signed request gets the stockpiles, encrypted.
        Check(app.Mobile is null, "FieldKit Mobile is off until turned on");
        app.SetMobile(true);
        Check(app.Mobile is not null, "FieldKit Mobile starts" + (app.MobileError is null ? "" : ": " + app.MobileError));
        if (app.Mobile is { } mobile)
        {
            var (mac, enc) = MobileCrypto.Derive(app.MobileKey());
            var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using var phone = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var ask = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{mobile.Port}/fkm/v1/stockpiles");
            ask.Headers.Add("X-FK-Time", t.ToString());
            ask.Headers.Add("X-FK-Sig", MobileCrypto.Sign(mac, "GET", "/fkm/v1/stockpiles", t));
            var answer = await phone.SendAsync(ask);
            var body = await answer.Content.ReadAsByteArrayAsync();
            var text = answer.IsSuccessStatusCode ? System.Text.Encoding.UTF8.GetString(MobileCrypto.Open(enc, body, $"/fkm/v1/stockpiles\n{t}")) : "";
            Check(text.Contains("Storage Depot") && !System.Text.Encoding.UTF8.GetString(body).Contains("Storage Depot"), "a paired phone gets the stockpiles, encrypted");
            var stranger = await phone.GetAsync($"http://127.0.0.1:{mobile.Port}/fkm/v1/stockpiles");
            Check(stranger.StatusCode == System.Net.HttpStatusCode.Unauthorized, "an unpaired device is refused");
            using var qr = PhoneWindow.Qr(MobilePairing.Uri(app.MobileKey(), ["192.168.1.20"], mobile.Port, "PC"));
            Check(qr.Width > 100, "the pairing QR code draws");
            lines.Add("INFO this PC's home-network addresses: " + string.Join(", ", MobilePairing.LocalAddresses()));
        }
        app.SetMobile(false);

        try
        {
            await Task.Delay(300);
            using var shot = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(shot, new Rectangle(Point.Empty, window.Size));
            var png = Path.ChangeExtension(output ?? Path.Combine(app.DataFolder, "selftest.txt"), ".png");
            shot.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            lines.Add("INFO window picture saved to " + png);
        }
        catch (Exception e) { lines.Add("INFO window picture not saved: " + e.Message); }

        var request = new HttpRequestMessage(HttpMethod.Get, "stockpiles");
        request.Headers.Add("Origin", "https://drewdidit.com");
        var piles = await http.SendAsync(request);
        Check(piles.IsSuccessStatusCode && (await piles.Content.ReadAsStringAsync()).Contains("Storage Depot"), "the Navigator page can read captured stockpiles");

        var other = new HttpRequestMessage(HttpMethod.Get, "stockpiles");
        other.Headers.Add("Origin", "https://example.com");
        Check((await http.SendAsync(other)).StatusCode == System.Net.HttpStatusCode.Forbidden, "other websites are refused");
        return ok;
    }
}
