using System.Net;
using System.Text;
using FieldKit.Core;
using Xunit;

namespace FieldKit.Tests;

public class RegimentLinkTests
{
    const string Csv = "Terminus - Cerberus Wake - Seaport - BB Boys - X: 0.27 Y: 0.74, 2026-12-02 18:00\nBasic Materials, 2400";

    sealed class Server : HttpMessageHandler
    {
        public bool Online = true;
        public readonly List<(string Path, string? Auth, string Body)> Calls = new();
        public Func<string, string?, (HttpStatusCode, string)> Answer = (_, _) => (HttpStatusCode.OK, "{}");
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            if (!Online) throw new HttpRequestException("offline");
            var body = r.Content is null ? "" : await r.Content.ReadAsStringAsync(c);
            Calls.Add((r.RequestUri!.AbsolutePath, r.Headers.Authorization?.Parameter, body));
            var (status, json) = Answer(r.RequestUri.AbsolutePath, r.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    static (RegimentLink Link, Server Server, Func<string?> Key) Make(string? key = null)
    {
        var server = new Server(); string? stored = key;
        var link = new RegimentLink(new HttpClient(server), () => stored, k => stored = k, server: "https://test/api/fieldkit");
        return (link, server, () => stored);
    }

    [Fact]
    public async Task Links_with_a_code_and_keeps_the_key()
    {
        var (link, server, key) = Make();
        server.Answer = (p, _) => p.EndsWith("/link") ? (HttpStatusCode.OK, "{\"token\":\"fk_abc\",\"displayName\":\"Drew\",\"faction\":\"warden\"}") : (HttpStatusCode.OK, "{}");
        Assert.Null(await link.LinkAsync("k7qm-4mx2", "PC"));
        Assert.Equal("fk_abc", key());
        Assert.Equal(new RegimentLink.State(true, "Drew", "warden"), link.Current);
        Assert.Contains("k7qm-4mx2", server.Calls[0].Body);
    }

    [Fact]
    public async Task A_bad_code_gives_the_servers_reason()
    {
        var (link, server, key) = Make();
        server.Answer = (_, _) => (HttpStatusCode.BadRequest, "{\"error\":\"That code is wrong, used or expired.\"}");
        Assert.Equal("That code is wrong, used or expired.", await link.LinkAsync("XXXX-XXXX", "PC"));
        Assert.Null(key()); Assert.False(link.Current.Linked);
    }

    [Fact]
    public async Task Captures_are_sent_with_the_key_and_kept_while_offline()
    {
        var (link, server, _) = Make("fk_abc");
        server.Online = false;
        await link.SendAsync(Csv, DateTimeOffset.Parse("2026-12-02T18:00:00Z"));
        Assert.Equal(1, link.Waiting);
        server.Online = true;
        server.Answer = (_, _) => (HttpStatusCode.OK, "{\"accepted\":true,\"newer\":true}");
        await link.FlushAsync();
        Assert.Equal(0, link.Waiting);
        var call = Assert.Single(server.Calls);
        Assert.Equal(("/api/fieldkit/capture", "fk_abc"), (call.Path, call.Auth));
        Assert.Contains("Cerberus Wake", call.Body);
        Assert.StartsWith("Sent to the regiment", link.LastResult);
    }

    [Fact]
    public async Task A_refused_capture_is_reported_and_dropped()
    {
        var (link, server, _) = Make("fk_abc");
        string? refused = null; link.Refused += r => refused = r;
        server.Answer = (_, _) => ((HttpStatusCode)422, "{\"error\":\"Bloody Palm Fort is held by the Colonials\",\"refused\":true}");
        await link.SendAsync(Csv, DateTimeOffset.Now);
        Assert.Equal("Bloody Palm Fort is held by the Colonials", refused);
        Assert.Equal(0, link.Waiting); Assert.True(link.Current.Linked);
    }

    [Fact]
    public async Task Losing_the_link_forgets_the_key()
    {
        var (link, server, key) = Make("fk_abc");
        server.Answer = (_, _) => (HttpStatusCode.Forbidden, "{\"error\":\"You are no longer in that regiment's Discord server.\",\"unlinked\":true}");
        await link.SendAsync(Csv, DateTimeOffset.Now);
        Assert.Null(key()); Assert.False(link.Current.Linked);
        Assert.Contains("no longer in", link.LastResult);
    }

    [Fact]
    public async Task Server_errors_keep_the_capture_for_later()
    {
        var (link, server, _) = Make("fk_abc");
        server.Answer = (_, _) => (HttpStatusCode.ServiceUnavailable, "{}");
        await link.SendAsync(Csv, DateTimeOffset.Now);
        Assert.Equal(1, link.Waiting);
    }

    [Fact]
    public async Task Unlink_tells_the_server_and_forgets()
    {
        var (link, server, key) = Make("fk_abc");
        await link.UnlinkAsync();
        Assert.Equal("/api/fieldkit/unlink", server.Calls.Single().Path);
        Assert.Null(key()); Assert.False(link.Current.Linked);
    }

    [Fact]
    public async Task Not_linked_means_nothing_is_sent()
    {
        var (link, server, _) = Make();
        await link.SendAsync(Csv, DateTimeOffset.Now);
        Assert.Empty(server.Calls);
    }

    // Against a running bot (local wrangler dev): FIELDKIT_E2E_SERVER and a fresh FIELDKIT_E2E_CODE.
    [Fact]
    public async Task Live_bot_link_and_capture()
    {
        var url = Environment.GetEnvironmentVariable("FIELDKIT_E2E_SERVER");
        var code = Environment.GetEnvironmentVariable("FIELDKIT_E2E_CODE");
        if (url is null || code is null) return;
        string? stored = null;
        var link = new RegimentLink(new HttpClient(), () => stored, k => stored = k, server: url);
        Assert.Null(await link.LinkAsync(code, "E2E"));
        await link.SendAsync(Csv, DateTimeOffset.UtcNow);
        Assert.Equal(0, link.Waiting);
        Assert.StartsWith("Sent to the regiment", link.LastResult);
        var again = await link.LinkAsync(code, "E2E");
        Assert.Contains("used", again);
    }
}
