using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace FieldKit.Core;

/// <summary>
/// A small read-only web server on this PC only (localhost), so the Navigator page on
/// drewdidit.com can see what FieldKit captured. Only pages from allowed origins may read
/// it. Endpoints: GET /status, GET /stockpiles, GET /events (server-sent events).
/// </summary>
public sealed class LocalServer : IDisposable
{
    public const int DefaultPort = 47810;
    private readonly HttpListener listener = new();
    private readonly StockpileStore store;
    private readonly Func<object> status;
    private readonly ConcurrentDictionary<Guid, HttpListenerResponse> streams = new();
    private readonly CancellationTokenSource stop = new();
    public int Port { get; }

    public LocalServer(StockpileStore store, Func<object> status, int port = DefaultPort)
    {
        this.store = store; this.status = status; Port = port;
        // "localhost" (not 127.0.0.1): Windows lets ordinary, non-admin programs listen
        // on localhost only. It answers on this PC alone, IPv4 and IPv6.
        listener.Prefixes.Add($"http://localhost:{port}/");
    }

    /// <summary>Pages allowed to read FieldKit: drewdidit.com, its Cloudflare preview
    /// deployments, and a page served from this PC for development.</summary>
    public static bool AllowedOrigin(string? origin)
    {
        if (string.IsNullOrEmpty(origin) || !Uri.TryCreate(origin, UriKind.Absolute, out var u)) return false;
        if (u.AbsolutePath != "/" || u.Query.Length > 0) return false;
        var host = u.Host.ToLowerInvariant();
        if (u.Scheme == "https" && (host == "drewdidit.com" || host == "www.drewdidit.com")) return true;
        if (u.Scheme == "https" && host.EndsWith("-drewdidit.stormworkstools.workers.dev", StringComparison.Ordinal) && !host.Contains('/')) return true;
        if (u.Scheme == "http" && (host == "localhost" || host == "127.0.0.1")) return true;
        return false;
    }

    public string Url => $"http://localhost:{Port}";

    public void Start()
    {
        listener.Start();
        _ = Task.Run(AcceptLoop);
        _ = Task.Run(KeepAlive);
    }

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception) when (stop.IsCancellationRequested || !listener.IsListening) { return; }
            catch (HttpListenerException) { continue; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request; var res = ctx.Response;
        try
        {
            var origin = req.Headers["Origin"];
            // Browsers send Origin on cross-site requests. Refuse other sites outright;
            // requests without an Origin (a person typing the URL) may read status only.
            if (origin is not null && !AllowedOrigin(origin)) { End(res, 403, "Origin not allowed"); return; }
            if (origin is not null)
            {
                res.AddHeader("Access-Control-Allow-Origin", origin);
                res.AddHeader("Vary", "Origin");
                // Lets Chrome's private-network check pass for this loopback-only server.
                res.AddHeader("Access-Control-Allow-Private-Network", "true");
            }
            res.AddHeader("Cache-Control", "no-store");
            res.AddHeader("X-Content-Type-Options", "nosniff");
            if (req.HttpMethod == "OPTIONS")
            {
                res.AddHeader("Access-Control-Allow-Methods", "GET");
                res.AddHeader("Access-Control-Allow-Headers", "Content-Type");
                End(res, 204, null); return;
            }
            if (req.HttpMethod != "GET") { End(res, 405, "Read only"); return; }
            switch (req.Url?.AbsolutePath)
            {
                case "/status": Json(res, status()); break;
                case "/stockpiles" when origin is not null: Json(res, store.All()); break;
                case "/events" when origin is not null: OpenStream(res); return;
                case "/stockpiles" or "/events": End(res, 403, "Open the FieldKit Navigator page to see stockpiles."); break;
                default: End(res, 404, "Not found"); break;
            }
        }
        catch (Exception) { try { res.Abort(); } catch { } }
    }

    private static void Json(HttpListenerResponse res, object value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, StockpileStore.Json);
        res.ContentType = "application/json; charset=utf-8";
        res.ContentLength64 = bytes.Length;
        res.OutputStream.Write(bytes);
        res.Close();
    }

    private static void End(HttpListenerResponse res, int code, string? text)
    {
        res.StatusCode = code;
        if (text is not null) { var b = Encoding.UTF8.GetBytes(text); res.ContentType = "text/plain; charset=utf-8"; res.ContentLength64 = b.Length; res.OutputStream.Write(b); }
        res.Close();
    }

    private void OpenStream(HttpListenerResponse res)
    {
        res.ContentType = "text/event-stream; charset=utf-8";
        res.SendChunked = true;
        var id = Guid.NewGuid();
        streams[id] = res;
        Send(id, res, "hello", status());
    }

    /// <summary>Tell every connected page about a new capture.</summary>
    public void Publish(string type, object payload)
    {
        foreach (var (id, res) in streams) Send(id, res, type, payload);
    }

    private void Send(Guid id, HttpListenerResponse res, string type, object payload)
    {
        try
        {
            var text = $"event: {type}\ndata: {JsonSerializer.Serialize(payload, StockpileStore.Json)}\n\n";
            lock (res) { res.OutputStream.Write(Encoding.UTF8.GetBytes(text)); res.OutputStream.Flush(); }
        }
        catch (Exception)
        {
            if (streams.TryRemove(id, out _)) try { res.Abort(); } catch { }
        }
    }

    private async Task KeepAlive()
    {
        while (!stop.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(20), stop.Token); } catch (OperationCanceledException) { return; }
            foreach (var (id, res) in streams)
                try { lock (res) { res.OutputStream.Write(": ping\n\n"u8); res.OutputStream.Flush(); } }
                catch { if (streams.TryRemove(id, out _)) try { res.Abort(); } catch { } }
        }
    }

    public int Connections => streams.Count;

    public void Dispose()
    {
        stop.Cancel();
        foreach (var res in streams.Values) try { res.Abort(); } catch { }
        try { listener.Stop(); listener.Close(); } catch { }
    }
}
