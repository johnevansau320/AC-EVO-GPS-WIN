using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace AcEvoGps.App;

/// <summary>
/// The small web server built into the app: serves the map, the web app and the car's position to phones and browsers on the LAN,
/// and speaks prompts sent by them on this PC. Plain TCP, so it needs no administrator rights.
/// </summary>
public sealed class BuiltInServer : IDisposable
{
    readonly AppSettings cfg;
    readonly Func<CarState?> car;
    readonly Func<InstalledMap?> map;
    readonly Action<string> say;
    readonly Func<string?> updateJson;   // is a newer Windows app available (for the phone / browser version)
    readonly Func<string>? shared;       // the PC's trip and marked roads (SharedState), mirrored by the phone / browser version
    TcpListener? listener;
    readonly CancellationTokenSource stop = new();
    public string? Problem { get; private set; }
    public int Port { get; private set; }

    public BuiltInServer(AppSettings cfg, Func<CarState?> car, Func<InstalledMap?> map, Action<string> say, Func<string?> updateJson, Func<string>? shared = null)
    {
        this.cfg = cfg; this.car = car; this.map = map; this.say = say; this.updateJson = updateJson; this.shared = shared;
    }

    public bool Start()
    {
        Port = cfg.ServerPort;
        try
        {
            listener = new TcpListener(IPAddress.Any, Port);
            listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
            listener.Start();
        }
        catch (SocketException e)
        {
            Problem = $"Port {Port} is in use (is another AC EVO GPS running?), so the phone / browser server is off: {e.Message}";
            return false;
        }
        _ = Task.Run(AcceptLoop);
        return true;
    }

    async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var c = await listener!.AcceptTcpClientAsync(stop.Token);
                _ = Task.Run(() => Handle(c));
            }
            catch { if (stop.IsCancellationRequested) return; }
        }
    }

    static string Mime(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8", ".js" => "application/javascript; charset=utf-8", ".css" => "text/css",
        ".json" => "application/json", ".webmanifest" => "application/manifest+json", ".png" => "image/png", ".ico" => "image/x-icon", _ => "application/octet-stream",
    };

    static async Task Reply(Stream s, int code, string ctype, byte[] body, bool noStore = true)
    {
        string status = code == 200 ? "OK" : code == 400 ? "Bad Request" : code == 404 ? "Not Found" : code == 503 ? "Service Unavailable" : "Error";
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {status}\r\nContent-Type: {ctype}\r\nContent-Length: {body.Length}\r\n" +
            "Access-Control-Allow-Origin: *\r\n" + (noStore ? "Cache-Control: no-store\r\n" : "") + "Connection: close\r\n\r\n");
        await s.WriteAsync(head);
        await s.WriteAsync(body);
    }

    static Task Json(Stream s, int code, string json) => Reply(s, code, "application/json", Encoding.UTF8.GetBytes(json));

    /// <summary>The installed map's file, streamed (it is several MB).</summary>
    static async Task SendFile(Stream s, string path)
    {
        using var f = File.OpenRead(path);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {f.Length}\r\n" +
            "Access-Control-Allow-Origin: *\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(head);
        await f.CopyToAsync(s);
    }

    string InfoJson()
    {
        var m = map();
        long bytes = 0;
        try { if (m != null) bytes = new FileInfo(m.MapPath).Length; } catch (IOException) { }
        return JsonSerializer.Serialize(new
        {
            name = "acevo-gps", game = "acevo", port = Port, mapVersion = m?.Version.ToString(),
            osmTimestamp = m?.OsmTimestamp?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture), bytes,
        });
    }

    async Task Handle(TcpClient client)
    {
        using var _ = client;
        try
        {
            client.ReceiveTimeout = client.SendTimeout = 15000;
            var s = client.GetStream();
            // read the request head
            var buf = new byte[65536]; int len = 0, headEnd = -1;
            while (headEnd < 0 && len < buf.Length)
            {
                int n = await s.ReadAsync(buf.AsMemory(len));
                if (n <= 0) return;
                len += n;
                headEnd = IndexOf(buf, len, "\r\n\r\n");
            }
            if (headEnd < 0) return;
            string head = Encoding.ASCII.GetString(buf, 0, headEnd);
            var lines = head.Split("\r\n");
            var parts = lines[0].Split(' ');
            if (parts.Length < 2) return;
            string method = parts[0], target = parts[1];
            int clen = 0;
            foreach (var l in lines.Skip(1)) if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l[15..].Trim(), out clen);
            clen = Math.Min(clen, 20000);
            var body = new byte[clen];
            int have = Math.Min(len - (headEnd + 4), clen);
            Array.Copy(buf, headEnd + 4, body, 0, have);
            while (have < clen) { int n = await s.ReadAsync(body.AsMemory(have, clen - have)); if (n <= 0) break; have += n; }
            string path = target.Split('?')[0];
            string query = target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "";

            switch (path)
            {
                case "/say":
                    {
                        string text = method == "POST" ? Encoding.UTF8.GetString(body) : ParseQuery(query, "text");
                        if (!string.IsNullOrWhiteSpace(text)) say(text.Trim()[..Math.Min(300, text.Trim().Length)]);
                        await Reply(s, 200, "text/plain", Encoding.ASCII.GetBytes("ok"));
                        return;
                    }
                case "/update":
                    await Json(s, 200, updateJson() ?? "{\"available\":false}");
                    return;
                case "/info":
                    await Json(s, 200, InfoJson());
                    return;
                case "/map.bin":
                    {
                        var m = map();
                        if (m == null || !File.Exists(m.MapPath)) { await Reply(s, 404, "text/plain", Encoding.ASCII.GetBytes("no map data")); return; }
                        await SendFile(s, m.MapPath);
                        return;
                    }
                case "/api/shared":
                    {
                        string? j = shared?.Invoke();
                        if (j == null) await Json(s, 503, "{\"error\":\"no data\"}");
                        else await Json(s, 200, j);
                        return;
                    }
                case "/api/telemetry":
                    {
                        var c = car();
                        if (c == null) await Json(s, 503, "{\"error\":\"no data\"}");
                        else await Json(s, 200, TelemetryJson.From(c));
                        return;
                    }
            }
            // the web app: files embedded in the exe
            string name = path == "/" ? "index.html" : path.TrimStart('/');
            if (name.Contains('/') || name.Contains('\\') || name.StartsWith('.')) { await Reply(s, 404, "text/plain", Encoding.ASCII.GetBytes("not found")); return; }
            using var res = typeof(BuiltInServer).Assembly.GetManifestResourceStream("web/" + name);
            if (res == null) { await Reply(s, 404, "text/plain", Encoding.ASCII.GetBytes("AC EVO GPS. Endpoints: /info, /map.bin, /api/telemetry, /api/shared, /say, /update, / (web app)")); return; }
            using var ms = new MemoryStream();
            res.CopyTo(ms);
            await Reply(s, 200, Mime(name), ms.ToArray());
        }
        catch { /* client went away */ }
    }

    static string ParseQuery(string q, string key)
    {
        foreach (var kv in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int i = kv.IndexOf('=');
            if (i > 0 && kv[..i] == key) return Uri.UnescapeDataString(kv[(i + 1)..].Replace('+', ' '));
        }
        return "";
    }

    static int IndexOf(byte[] b, int len, string marker)
    {
        var m = Encoding.ASCII.GetBytes(marker);
        for (int i = 0; i <= len - m.Length; i++)
        {
            int k = 0;
            while (k < m.Length && b[i + k] == m[k]) k++;
            if (k == m.Length) return i;
        }
        return -1;
    }

    public void Dispose() { stop.Cancel(); try { listener?.Stop(); } catch { /* already closed */ } }
}
