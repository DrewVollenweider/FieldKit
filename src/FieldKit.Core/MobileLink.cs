using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FieldKit.Core;

/// <summary>
/// The shared secret between FieldKit and a paired FieldKit Mobile, and what both sides do
/// with it. The pairing key (32 random bytes) travels once, in the QR code. Requests carry
/// a signature made with it, and replies are encrypted with it, so another device on the
/// same Wi-Fi can neither read the stockpiles nor ask for them.
///
/// Request: GET path, headers X-FK-Time (unix seconds) and X-FK-Sig (base64url HMAC-SHA256
/// over "fkm1\nGET\n{path}\n{time}" with the MAC key). Reply body: 12-byte nonce, then
/// AES-256-GCM ciphertext and its 16-byte tag, with "{path}\n{time}" as associated data.
/// Both keys come from the pairing key: HMAC-SHA256(pairing key, "fkm1 mac" / "fkm1 enc").
/// </summary>
public static class MobileCrypto
{
    public const int KeySize = 32;
    public static readonly TimeSpan Skew = TimeSpan.FromMinutes(5);

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeySize);

    public static (byte[] Mac, byte[] Enc) Derive(byte[] pairingKey) =>
        (HMACSHA256.HashData(pairingKey, "fkm1 mac"u8), HMACSHA256.HashData(pairingKey, "fkm1 enc"u8));

    public static string Sign(byte[] macKey, string method, string path, long time) =>
        B64Url(HMACSHA256.HashData(macKey, Encoding.UTF8.GetBytes($"fkm1\n{method}\n{path}\n{time}")));

    public static bool Verify(byte[] macKey, string method, string path, string? time, string? signature, DateTimeOffset now)
    {
        if (!long.TryParse(time, out var t) || signature is null) return false;
        if (Math.Abs(now.ToUnixTimeSeconds() - t) > Skew.TotalSeconds) return false;
        byte[] given;
        try { given = FromB64Url(signature); } catch (FormatException) { return false; }
        var expected = FromB64Url(Sign(macKey, method, path, t));
        return CryptographicOperations.FixedTimeEquals(given, expected);
    }

    public static byte[] Seal(byte[] encKey, byte[] plaintext, string associated)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var output = new byte[12 + plaintext.Length + 16];
        nonce.CopyTo(output, 0);
        using var aes = new AesGcm(encKey, 16);
        aes.Encrypt(nonce, plaintext, output.AsSpan(12, plaintext.Length), output.AsSpan(12 + plaintext.Length), Encoding.UTF8.GetBytes(associated));
        return output;
    }

    public static byte[] Open(byte[] encKey, byte[] sealedBytes, string associated)
    {
        if (sealedBytes.Length < 28) throw new CryptographicException("Too short");
        var plain = new byte[sealedBytes.Length - 28];
        using var aes = new AesGcm(encKey, 16);
        aes.Decrypt(sealedBytes.AsSpan(0, 12), sealedBytes.AsSpan(12, plain.Length), sealedBytes.AsSpan(sealedBytes.Length - 16), plain, Encoding.UTF8.GetBytes(associated));
        return plain;
    }

    public static string B64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromB64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}

/// <summary>What the QR code holds: fieldkit://pair?v=1&amp;k=KEY&amp;p=PORT&amp;h=IP,IP&amp;n=PC NAME</summary>
public static class MobilePairing
{
    public static string Uri(byte[] pairingKey, IEnumerable<string> hosts, int port, string pcName) =>
        $"fieldkit://pair?v=1&k={MobileCrypto.B64Url(pairingKey)}&p={port}&h={string.Join(',', hosts)}&n={System.Uri.EscapeDataString(pcName)}";

    /// <summary>This PC's private IPv4 addresses on connected networks (home Wi-Fi or wired), best first.</summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        var found = new List<(string Address, int Rank)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var gateway = nic.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
                foreach (var a in nic.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork || !IsPrivate(a.Address)) continue;
                    found.Add((a.Address.ToString(), (gateway ? 0 : 2) + (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1)));
                }
            }
        }
        catch (NetworkInformationException) { }
        return found.OrderBy(f => f.Rank).Select(f => f.Address).Distinct().ToList();
    }

    public static bool IsPrivate(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168));
    }
}

/// <summary>
/// The server FieldKit Mobile talks to, on the home network, only while the player has
/// turned it on. Read-only: GET /fkm/v1/hello and GET /fkm/v1/stockpiles, each signed with
/// the pairing key and answered encrypted with it. Built on plain sockets because Windows
/// lets ordinary programs listen on the network that way (the firewall asks once), where
/// the localhost server's HttpListener would need administrator rights.
/// </summary>
public sealed class MobileServer : IDisposable
{
    public const int DefaultPort = 47811;
    private const int MaxRequest = 8 * 1024;
    private readonly byte[] macKey, encKey;
    private readonly Func<object> stockpiles;
    private readonly string pcName;
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim slots = new(8);

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public DateTimeOffset? LastSync { get; private set; }
    public event Action? Synced;

    public MobileServer(byte[] pairingKey, Func<object> stockpiles, string pcName, int port = DefaultPort, IPAddress? bind = null)
    {
        (macKey, encKey) = MobileCrypto.Derive(pairingKey);
        this.stockpiles = stockpiles; this.pcName = pcName;
        listener = new TcpListener(bind ?? IPAddress.Any, port);
    }

    public void Start()
    {
        listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop.Token); }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            catch (SocketException) { continue; }
            if (!await slots.WaitAsync(0)) { client.Dispose(); continue; }
            _ = Task.Run(async () => { try { await Serve(client); } finally { slots.Release(); client.Dispose(); } });
        }
    }

    private async Task Serve(TcpClient client)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var stream = client.GetStream();
        try
        {
            var head = await ReadHead(stream, timeout.Token);
            if (head is null) { await Reply(stream, 400, "text/plain", "Bad request"u8.ToArray(), timeout.Token); return; }
            var lines = head.Split("\r\n");
            var first = lines[0].Split(' ');
            if (first.Length != 3) { await Reply(stream, 400, "text/plain", "Bad request"u8.ToArray(), timeout.Token); return; }
            var (method, path) = (first[0], first[1]);
            var headers = lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2)
                .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);

            if (method != "GET") { await Reply(stream, 405, "text/plain", "Read only"u8.ToArray(), timeout.Token); return; }
            if (path is not ("/fkm/v1/hello" or "/fkm/v1/stockpiles")) { await Reply(stream, 404, "text/plain", "Not found"u8.ToArray(), timeout.Token); return; }
            headers.TryGetValue("X-FK-Time", out var time);
            headers.TryGetValue("X-FK-Sig", out var sig);
            if (!MobileCrypto.Verify(macKey, method, path, time, sig, DateTimeOffset.UtcNow))
            {
                await Task.Delay(500, timeout.Token); // slows guessing
                await Reply(stream, 401, "text/plain", "Not paired"u8.ToArray(), timeout.Token);
                return;
            }
            object body = path == "/fkm/v1/hello" ? new { v = 1, pc = pcName } : stockpiles();
            var json = JsonSerializer.SerializeToUtf8Bytes(body, StockpileStore.Json);
            await Reply(stream, 200, "application/octet-stream", MobileCrypto.Seal(encKey, json, $"{path}\n{time}"), timeout.Token);
            LastSync = DateTimeOffset.Now;
            Synced?.Invoke();
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException) { }
    }

    private static async Task<string?> ReadHead(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[MaxRequest];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), token);
            if (n == 0) return null;
            read += n;
            var end = buffer.AsSpan(0, read).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return Encoding.ASCII.GetString(buffer, 0, end);
        }
        return null;
    }

    private static async Task Reply(NetworkStream stream, int code, string type, byte[] body, CancellationToken token)
    {
        var reason = code switch { 200 => "OK", 400 => "Bad Request", 401 => "Unauthorized", 404 => "Not Found", 405 => "Method Not Allowed", _ => "Error" };
        var head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token);
        await stream.WriteAsync(body, token);
        await stream.FlushAsync(token);
    }

    public void Dispose()
    {
        stop.Cancel();
        try { listener.Stop(); } catch { }
    }
}
