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
