using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace AcEvoGps.App.Tests;

public class ServerTests : IDisposable
{
    readonly string _dir = MapDataTests.TempDir();
    public ServerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static CarState Driving() => new()
    {
        Connected = true, GameName = "ACEVO", Status = CarStatus.Driving, HasPosition = true,
        X = 123.5f, Z = -456.25f, ReportedHeadingDeg = 0.75f, SpeedKmh = 88, SpeedLimitKmh = 100,
    };

    [Fact]
    public void Telemetry_json_has_the_ats_fields()
    {
        using var doc = JsonDocument.Parse(TelemetryJson.From(Driving()));
        var r = doc.RootElement;

        Assert.True(r.GetProperty("game").GetProperty("connected").GetBoolean());
        Assert.False(r.GetProperty("game").GetProperty("paused").GetBoolean());
        Assert.Equal("ACEVO", r.GetProperty("game").GetProperty("gameName").GetString());
        Assert.Equal("driving", r.GetProperty("game").GetProperty("status").GetString());
        var p = r.GetProperty("truck").GetProperty("placement");
        Assert.Equal(123.5, p.GetProperty("x").GetDouble(), 3);
        Assert.Equal(0, p.GetProperty("y").GetDouble());
        Assert.Equal(-456.25, p.GetProperty("z").GetDouble(), 3);
        Assert.Equal(0.75, p.GetProperty("heading").GetDouble(), 4);   // driving east
        Assert.Equal(88, r.GetProperty("truck").GetProperty("speed").GetDouble(), 3);
        Assert.Equal(100, r.GetProperty("navigation").GetProperty("speedLimit").GetDouble());
    }

    [Theory]
    [InlineData(CarStatus.NotRunning, "notRunning", false)]
    [InlineData(CarStatus.InMenus, "inMenus", false)]
    [InlineData(CarStatus.NotFreeRoam, "notFreeRoam", false)]
    [InlineData(CarStatus.Paused, "paused", true)]
    [InlineData(CarStatus.NoCalibration, "noCalibration", false)]
    public void Telemetry_json_status_without_position(CarStatus status, string expected, bool paused)
    {
        var s = new CarState { Connected = status != CarStatus.NotRunning, Paused = paused, GameName = "ACEVO", Status = status };

        using var doc = JsonDocument.Parse(TelemetryJson.From(s));
        var g = doc.RootElement.GetProperty("game");

        Assert.Equal(expected, g.GetProperty("status").GetString());
        Assert.False(g.GetProperty("connected").GetBoolean());   // only true with a position
        Assert.Equal(paused, g.GetProperty("paused").GetBoolean());
    }

    internal static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    (BuiltInServer Server, HttpClient Http) Start(InstalledMap? map, CarState? car, List<string>? said = null)
    {
        var cfg = new AppSettings { ServerPort = FreePort() };
        var srv = new BuiltInServer(cfg, () => car, () => map, t => said?.Add(t), () => null);
        Assert.True(srv.Start(), srv.Problem);
        return (srv, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{cfg.ServerPort}") });
    }

    [Fact]
    public async Task Server_serves_info_map_and_telemetry()
    {
        string mapPath = MapDataTests.WriteSampleMap(_dir);
        Assert.True(PackageVersion.TryParse("2026.12.15-3", out var version));
        var map = new InstalledMap(version, _dir, mapPath, null, true, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var said = new List<string>();
        var (srv, http) = Start(map, Driving(), said);
        using (srv) using (http)
        {
            using var info = JsonDocument.Parse(await http.GetStringAsync("/info"));
            Assert.Equal("acevo-gps", info.RootElement.GetProperty("name").GetString());
            Assert.Equal("acevo", info.RootElement.GetProperty("game").GetString());
            Assert.Equal("2026.12.15-3", info.RootElement.GetProperty("mapVersion").GetString());
            Assert.Equal(new FileInfo(mapPath).Length, info.RootElement.GetProperty("bytes").GetInt64());

            Assert.Equal(File.ReadAllBytes(mapPath), await http.GetByteArrayAsync("/map.bin"));

            var tel = await http.GetAsync("/api/telemetry");
            Assert.Equal(HttpStatusCode.OK, tel.StatusCode);
            using var t = JsonDocument.Parse(await tel.Content.ReadAsStringAsync());
            Assert.Equal(123.5, t.RootElement.GetProperty("truck").GetProperty("placement").GetProperty("x").GetDouble(), 3);

            var say = await http.GetAsync("/say?text=Hello+there");
            Assert.Equal(HttpStatusCode.OK, say.StatusCode);
            Assert.Equal(new[] { "Hello there" }, said);

            Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/drops.json")).StatusCode);
        }
    }

    [Fact]
    public async Task Server_without_map_answers_404()
    {
        var (srv, http) = Start(null, null);
        using (srv) using (http)
        {
            var map = await http.GetAsync("/map.bin");
            Assert.Equal(HttpStatusCode.NotFound, map.StatusCode);
            Assert.Equal("no map data", await map.Content.ReadAsStringAsync());

            var tel = await http.GetAsync("/api/telemetry");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, tel.StatusCode);
            Assert.Equal("no data", JsonDocument.Parse(await tel.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        }
    }

    [Fact]
    public void Busy_port_is_reported()
    {
        var l = new TcpListener(IPAddress.Any, 0);
        l.Start();
        try
        {
            var srv = new BuiltInServer(new AppSettings { ServerPort = ((IPEndPoint)l.LocalEndpoint).Port }, () => null, () => null, _ => { }, () => null);
            Assert.False(srv.Start());
            Assert.StartsWith($"Port {((IPEndPoint)l.LocalEndpoint).Port} is in use (is another AC EVO GPS running?)", srv.Problem);
        }
        finally { l.Stop(); }
    }

    [Fact]
    public async Task Serves_the_web_app()
    {
        var (srv, http) = Start(null, null);
        using (srv)
        {
            var page = await http.GetAsync("/");
            Assert.Equal(System.Net.HttpStatusCode.OK, page.StatusCode);
            Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
            string html = await page.Content.ReadAsStringAsync();
            Assert.Contains("AC EVO GPS", html);
            var scripts = System.Text.RegularExpressions.Regex.Matches(html, "<script src=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
            Assert.Contains("guidance.js", scripts);
            Assert.Contains("search.js", scripts);
            foreach (var src in scripts)
            {
                var r = await http.GetAsync("/" + src);
                Assert.True(r.StatusCode == System.Net.HttpStatusCode.OK, src + " gives " + r.StatusCode);
                Assert.Equal("application/javascript", r.Content.Headers.ContentType?.MediaType);
            }
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync("/test/load.mjs")).StatusCode);
            Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync("/load.mjs")).StatusCode);
        }
    }
}
