using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using FieldKit.Core;
using Xunit;

public class StockpileCsvTests
{
    // Format as read by the Navigator's existing parser (stockpile.mjs). Replace with
    // real copies from the game once available.
    const string Depot = "Deadlands - Abandoned Ward - Storage Depot - Public - X: 0.412 Y: 0.633, 2026-11-30 14:02\n" +
                         "Basic Materials,1200\nRefined Materials (crate),15\n\"Rifle, Long\",40\nShirts (crate),0\n";

    [Fact]
    public void Reads_header_and_items()
    {
        var s = StockpileCsv.Parse(Depot);
        Assert.Equal(("Deadlands", "Abandoned Ward", "Storage Depot", "Public"), (s.Hex, s.Town, s.Type, s.Name));
        Assert.Equal(0.412, s.X, 6); Assert.Equal(0.633, s.Y, 6);
        Assert.Equal(3, s.Items.Count); // zero counts dropped
        Assert.Contains(s.Items, i => i.Item == "Refined Materials" && i.Crated && i.Quantity == 15);
        Assert.Contains(s.Items, i => i.Item == "Rifle, Long" && i.Quantity == 40);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("my password is hunter2")]
    [InlineData("A - B - X: 0.5 Y: 0.5, now")] // fewer than three fields
    [InlineData("")]
    public void Ignores_text_that_is_not_a_stockpile(string text) => Assert.False(StockpileCsv.LooksLikeStockpile(text));

    [Fact]
    public void Rejects_positions_outside_the_hex() =>
        Assert.False(StockpileCsv.TryParse("A - B - Seaport - X: 1.4 Y: 0.5, now\nX,1", out _, out var e) && e is null);

    [Fact]
    public void Public_and_reserve_at_one_seaport_are_different_stockpiles()
    {
        var a = StockpileCsv.Parse("Hex - Town - Seaport - Public - X: 0.5 Y: 0.5, t\nA,1");
        var b = StockpileCsv.Parse("Hex - Town - Seaport - Reserve Alpha - X: 0.5 Y: 0.5, t\nA,1");
        Assert.NotEqual(a.Key, b.Key);
    }

    [Fact]
    public void Windows_line_endings_and_a_byte_order_mark() =>
        Assert.Equal(2, StockpileCsv.Parse("﻿" + Depot.Replace("\n", "\r\n")).Items.Count - 1);
}

public class StoreTests
{
    static string Folder() { var d = Path.Combine(Path.GetTempPath(), "fieldkit-" + Guid.NewGuid()); Directory.CreateDirectory(d); return d; }
    static Stockpile Pile(long bmats) => StockpileCsv.Parse($"Deadlands - Ward - Storage Depot - Public - X: 0.4 Y: 0.6, t\nBasic Materials,{bmats}\nShirts,5");

    [Fact]
    public void A_new_copy_replaces_the_entry_and_records_what_changed()
    {
        var store = new StockpileStore(Folder());
        store.Add(Pile(1000), DateTimeOffset.UtcNow);
        var e = store.Add(Pile(1120), DateTimeOffset.UtcNow);
        Assert.Single(store.All());
        Assert.Equal(2, e.Copies);
        var c = Assert.Single(e.Changes);
        Assert.Equal(("Basic Materials", 120L), (c.Item, c.Delta));
    }

    [Fact]
    public void Survives_a_restart()
    {
        var dir = Folder();
        new StockpileStore(dir).Add(Pile(10), DateTimeOffset.UtcNow);
        Assert.Single(new StockpileStore(dir).All());
    }

    [Fact]
    public void A_new_war_archives_the_old_list_and_starts_empty()
    {
        var dir = Folder(); var store = new StockpileStore(dir);
        store.SetWar(142); store.Add(Pile(10), DateTimeOffset.UtcNow);
        Assert.False(store.SetWar(142));
        Assert.True(store.SetWar(143));
        Assert.Empty(store.All());
        Assert.True(File.Exists(Path.Combine(dir, "stockpiles-war142.json")));
    }

    [Fact]
    public void Capture_ignores_other_clipboard_text_and_duplicate_notifications()
    {
        var store = new StockpileStore(Folder()); var cap = new Capture(store, null);
        Assert.Null(cap.OnClipboardText("some chat message", DateTimeOffset.UtcNow));
        var text = "Deadlands - Ward - Storage Depot - Public - X: 0.4 Y: 0.6, t\nShirts,5";
        Assert.NotNull(cap.OnClipboardText(text, DateTimeOffset.UtcNow));
        Assert.Null(cap.OnClipboardText(text, DateTimeOffset.UtcNow));
        Assert.Single(store.All());
    }
}

public class ServerTests
{
    static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    [Theory]
    [InlineData("https://drewdidit.com", true)]
    [InlineData("https://ccr-b86f8040-fvr7gt-drewdidit.stormworkstools.workers.dev", true)]
    [InlineData("http://localhost:8765", true)]
    [InlineData("https://evil.example", false)]
    [InlineData("https://drewdidit.com.evil.example", false)]
    [InlineData("http://drewdidit.com", false)]
    [InlineData(null, false)]
    public void Only_drewdidit_pages_may_read(string? origin, bool allowed) => Assert.Equal(allowed, LocalServer.AllowedOrigin(origin));

    [Fact]
    public async Task Pages_get_existing_stockpiles_and_live_captures()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fieldkit-" + Guid.NewGuid());
        var store = new StockpileStore(dir); var port = FreePort();
        using var server = new LocalServer(store, () => new { app = "FieldKit" }, port);
        server.Start();
        var cap = new Capture(store, server);
        cap.OnClipboardText("Deadlands - Ward - Storage Depot - Public - X: 0.4 Y: 0.6, t\nShirts,5", DateTimeOffset.UtcNow);
        using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{port}/") };

        var other = new HttpRequestMessage(HttpMethod.Get, "stockpiles"); other.Headers.Add("Origin", "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(other)).StatusCode);

        var list = new HttpRequestMessage(HttpMethod.Get, "stockpiles"); list.Headers.Add("Origin", "https://drewdidit.com");
        var res = await http.SendAsync(list);
        Assert.Equal("https://drewdidit.com", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("Storage Depot", await res.Content.ReadAsStringAsync());

        var ev = new HttpRequestMessage(HttpMethod.Get, "events"); ev.Headers.Add("Origin", "https://drewdidit.com");
        var stream = await (await http.SendAsync(ev, HttpCompletionOption.ResponseHeadersRead)).Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        Assert.Equal("event: hello", await reader.ReadLineAsync());
        await reader.ReadLineAsync(); await reader.ReadLineAsync();
        cap.OnClipboardText("Deadlands - Ward - Seaport - Reserve - X: 0.5 Y: 0.5, t\nShirts,9", DateTimeOffset.UtcNow);
        Assert.Equal("event: stockpile", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Contains("Seaport", await reader.ReadLineAsync());
    }
}

public class WarTests
{
    [Fact]
    public void Phase_comes_from_the_war_record()
    {
        Assert.Equal("conquest", WarInfo.From(new WarInfo.War(143, null, null), "x")!.Phase);
        Assert.Equal("resistance", WarInfo.From(new WarInfo.War(142, 1795843129066, 1795844029068), "x")!.Phase);
        Assert.Null(WarInfo.From(new WarInfo.War(0, null, null), "x"));
    }

    [Fact]
    public async Task Falls_back_to_the_drewdidit_tracker_when_the_war_api_is_down()
    {
        var http = new HttpClient(new Fake()) { Timeout = TimeSpan.FromSeconds(5) };
        var war = await WarInfo.CurrentAsync(http);
        Assert.Equal((142, "resistance", "DrewDidIt war tracker"), (war!.Number, war.Phase, war.Source));
    }

    sealed class Fake : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) =>
            Task.FromResult(r.RequestUri!.Host == "drewdidit.com"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"meta\":{\"war\":{\"warNumber\":142,\"conquestEndTime\":1795843129066,\"resistanceStartTime\":1795844029068}},\"regions\":[]}") }
                : new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
    }
}

public class LocatorTests
{
    static StockpileEntry Entry(string csv, DateTimeOffset at) => new(StockpileCsv.Parse(csv), at, 1, []);
    static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, Freshness.Fresh)]
    [InlineData(59, Freshness.Fresh)]
    [InlineData(60, Freshness.Aging)]
    [InlineData(359, Freshness.Aging)]
    [InlineData(360, Freshness.Stale)]
    public void Freshness_by_age(int minutes, Freshness expected) => Assert.Equal(expected, Age.Of(TimeSpan.FromMinutes(minutes)));

    [Theory]
    [InlineData(0.5, "just now")]
    [InlineData(47, "47m ago")]
    [InlineData(190, "3h 10m ago")]
    [InlineData(3000, "2d ago")]
    public void Ago_text(double minutes, string expected) => Assert.Equal(expected, Age.Ago(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Finds_items_by_name_freshest_first_then_largest()
    {
        var old = Entry("Westgate - Kingstone - Seaport - Public - X: 0.5 Y: 0.5, t\nBasic Materials,3000\n7.62mm (crate),40", Now.AddHours(-8));
        var fresh = Entry("Deadlands - Lockheed - Storage Depot - Front - X: 0.2 Y: 0.2, t\nBasic Materials,800\nRefined Materials,600", Now.AddMinutes(-5));
        var hits = Locator.Find([old, fresh], "basic");
        Assert.Equal(new long[] { 800, 3000 }, hits.Select(h => h.Item.Quantity));
        Assert.Equal(4, Locator.Find([old, fresh], "  ").Count);
        Assert.Single(Locator.Find([old, fresh], "7.62"));
        Assert.Empty(Locator.Find([old, fresh], "shirts"));
    }

    [Fact]
    public void Can_limit_to_one_stockpile()
    {
        var a = Entry("Westgate - Kingstone - Seaport - Public - X: 0.5 Y: 0.5, t\nBasic Materials,3000", Now);
        var b = Entry("Deadlands - Lockheed - Storage Depot - Front - X: 0.2 Y: 0.2, t\nBasic Materials,800", Now);
        var hits = Locator.Find([a, b], "", b.Key);
        Assert.Equal(800, Assert.Single(hits).Item.Quantity);
    }
}

public class MobileLinkTests
{
    static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    [Fact]
    public void Seal_and_open_round_trip_and_detect_tampering()
    {
        var (_, enc) = MobileCrypto.Derive(Key);
        var box = MobileCrypto.Seal(enc, "hello"u8.ToArray(), "/fkm/v1/hello\n1");
        Assert.Equal("hello", System.Text.Encoding.UTF8.GetString(MobileCrypto.Open(enc, box, "/fkm/v1/hello\n1")));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => MobileCrypto.Open(enc, box, "/fkm/v1/hello\n2"));
        box[20] ^= 1;
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => MobileCrypto.Open(enc, box, "/fkm/v1/hello\n1"));
    }

    [Fact]
    public void Signatures_check_key_path_and_time()
    {
        var (mac, _) = MobileCrypto.Derive(Key);
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var sig = MobileCrypto.Sign(mac, "GET", "/fkm/v1/stockpiles", 1_800_000_000);
        Assert.True(MobileCrypto.Verify(mac, "GET", "/fkm/v1/stockpiles", "1800000000", sig, now));
        Assert.False(MobileCrypto.Verify(mac, "GET", "/fkm/v1/hello", "1800000000", sig, now));
        Assert.False(MobileCrypto.Verify(mac, "GET", "/fkm/v1/stockpiles", "1800000000", sig, now.AddMinutes(6)));
        Assert.False(MobileCrypto.Verify(MobileCrypto.Derive(new byte[32]).Mac, "GET", "/fkm/v1/stockpiles", "1800000000", sig, now));
        Assert.False(MobileCrypto.Verify(mac, "GET", "/fkm/v1/stockpiles", "1800000000", "not base64!", now));
    }

    [Fact]
    public void Pairing_link_holds_key_port_hosts_and_name()
    {
        var uri = MobilePairing.Uri(Key, ["192.168.1.20", "10.0.0.5"], 47811, "Drew's PC");
        Assert.StartsWith("fieldkit://pair?v=1&k=", uri);
        Assert.Contains("&p=47811&h=192.168.1.20,10.0.0.5&n=Drew%27s%20PC", uri);
        Assert.Equal(Key, MobileCrypto.FromB64Url(uri.Split("k=")[1].Split('&')[0]));
        Assert.True(MobilePairing.IsPrivate(System.Net.IPAddress.Parse("192.168.0.4")));
        Assert.False(MobilePairing.IsPrivate(System.Net.IPAddress.Parse("8.8.8.8")));
    }

    static async Task<(int Code, byte[] Body)> Get(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(System.Net.IPAddress.Loopback, port);
        var s = client.GetStream();
        await s.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request));
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms);
        var all = ms.ToArray();
        var split = all.AsSpan().IndexOf("\r\n\r\n"u8);
        var head = System.Text.Encoding.ASCII.GetString(all, 0, split);
        return (int.Parse(head.Split(' ')[1]), all[(split + 4)..]);
    }

    [Fact]
    public async Task Server_answers_signed_requests_encrypted_and_refuses_others()
    {
        using var server = new MobileServer(Key, () => new { stockpiles = new[] { "Seaport" } }, "Test PC", 0, System.Net.IPAddress.Loopback);
        server.Start();
        var (mac, enc) = MobileCrypto.Derive(Key);
        var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var path = "/fkm/v1/stockpiles";
        var ok = await Get(server.Port, $"GET {path} HTTP/1.1\r\nHost: x\r\nX-FK-Time: {t}\r\nX-FK-Sig: {MobileCrypto.Sign(mac, "GET", path, t)}\r\n\r\n");
        Assert.Equal(200, ok.Code);
        Assert.DoesNotContain("Seaport", System.Text.Encoding.UTF8.GetString(ok.Body)); // encrypted on the wire
        Assert.Contains("Seaport", System.Text.Encoding.UTF8.GetString(MobileCrypto.Open(enc, ok.Body, $"{path}\n{t}")));
        Assert.NotNull(server.LastSync);

        var hello = await Get(server.Port, $"GET /fkm/v1/hello HTTP/1.1\r\nX-FK-Time: {t}\r\nX-FK-Sig: {MobileCrypto.Sign(mac, "GET", "/fkm/v1/hello", t)}\r\n\r\n");
        Assert.Contains("Test PC", System.Text.Encoding.UTF8.GetString(MobileCrypto.Open(enc, hello.Body, $"/fkm/v1/hello\n{t}")));

        Assert.Equal(401, (await Get(server.Port, $"GET {path} HTTP/1.1\r\nX-FK-Time: {t}\r\nX-FK-Sig: AAAA\r\n\r\n")).Code);
        Assert.Equal(401, (await Get(server.Port, $"GET {path} HTTP/1.1\r\n\r\n")).Code);
        Assert.Equal(405, (await Get(server.Port, $"POST {path} HTTP/1.1\r\nContent-Length: 0\r\n\r\n")).Code);
        Assert.Equal(404, (await Get(server.Port, "GET /stockpiles HTTP/1.1\r\n\r\n")).Code);
    }
}

public class MobileLinkVectorTests
{
    // Made independently (Python "cryptography"); FieldKit Mobile's LinkTest checks the same values.
    const string Key = "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA";
    const string Sig = "G7bFxGCGZ_rIRquvXlAl_tIDhnl3ZM1B7b3_lAOITPk";
    const string Box = "ZGVmZ2hpamtsbW5vWD2K9leW88nAc57Tzt2S3tAqSXka5uEx36aZe9pl9K57VDAPiEo";

    [Fact]
    public void Matches_the_shared_test_vector()
    {
        var (mac, enc) = MobileCrypto.Derive(MobileCrypto.FromB64Url(Key));
        Assert.Equal(Sig, MobileCrypto.Sign(mac, "GET", "/fkm/v1/stockpiles", 1_800_000_000));
        Assert.Equal("{\"v\":1,\"pc\":\"Test PC\"}", System.Text.Encoding.UTF8.GetString(MobileCrypto.Open(enc, MobileCrypto.FromB64Url(Box), "/fkm/v1/hello\n1800000000")));
    }
}
