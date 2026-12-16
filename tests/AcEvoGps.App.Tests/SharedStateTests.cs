using System.Net.Http;
using System.Text.Json;

namespace AcEvoGps.App.Tests;

/// <summary>What the PC shares with the tablet and web app: its trip (mirrored one way) and the roads marked on it.</summary>
public class SharedStateTests
{
    static SharedTrip Trip(string dest = "Adenau") => new(
        new StopPoint { X = 100.5f, Z = -200.25f, Name = dest },
        new[] { new StopPoint { X = 10, Z = 20, Name = "Fuel" } },
        "SCENIC");

    [Fact]
    public void Json_carries_the_trip_and_the_marked_roads()
    {
        string json = SharedState.Json(Trip(), new[] { (WayId: 4711L, X: 1.5, Z: 2.5) }, new[] { (X: 3f, Z: 4f) });
        var r = JsonDocument.Parse(json).RootElement;

        Assert.False(string.IsNullOrEmpty(r.GetProperty("rev").GetString()));
        var t = r.GetProperty("trip");
        Assert.Equal("Adenau", t.GetProperty("dest").GetProperty("name").GetString());
        Assert.Equal(100.5, t.GetProperty("dest").GetProperty("x").GetDouble(), 3);
        Assert.Equal(-200.25, t.GetProperty("dest").GetProperty("z").GetDouble(), 3);
        Assert.Equal("Fuel", t.GetProperty("stops")[0].GetProperty("name").GetString());
        Assert.Equal("SCENIC", t.GetProperty("mode").GetString());
        var nd = r.GetProperty("notDrivable")[0];
        Assert.Equal(4711, nd.GetProperty("wayId").GetInt64());
        Assert.Equal(1.5, nd.GetProperty("x").GetDouble(), 3);
        Assert.Equal(4, r.GetProperty("avoid")[0].GetProperty("z").GetDouble(), 3);
    }

    [Fact]
    public void No_trip_is_null()
    {
        var r = JsonDocument.Parse(SharedState.Json(null, Array.Empty<(long, double, double)>(), Array.Empty<(float, float)>())).RootElement;
        Assert.Equal(JsonValueKind.Null, r.GetProperty("trip").ValueKind);
        Assert.Equal(0, r.GetProperty("notDrivable").GetArrayLength());
    }

    [Fact]
    public void Rev_changes_exactly_when_the_content_does()
    {
        var nd = new[] { (WayId: 1L, X: 0.0, Z: 0.0) }; var av = Array.Empty<(float, float)>();
        string Rev(string j) => JsonDocument.Parse(j).RootElement.GetProperty("rev").GetString()!;
        Assert.Equal(Rev(SharedState.Json(Trip(), nd, av)), Rev(SharedState.Json(Trip(), nd, av)));
        Assert.NotEqual(Rev(SharedState.Json(Trip(), nd, av)), Rev(SharedState.Json(Trip("Mayen"), nd, av)));
        Assert.NotEqual(Rev(SharedState.Json(Trip(), nd, av)), Rev(SharedState.Json(null, nd, av)));
        Assert.NotEqual(Rev(SharedState.Json(Trip(), nd, av)), Rev(SharedState.Json(Trip(), nd, new[] { (1f, 1f) })));
    }

    [Fact]
    public async Task Server_serves_the_shared_state()
    {
        var cfg = new AppSettings { ServerPort = ServerTests.FreePort() };
        string json = SharedState.Json(Trip(), Array.Empty<(long, double, double)>(), Array.Empty<(float, float)>());
        using var srv = new BuiltInServer(cfg, () => null, () => null, _ => { }, () => null, () => json);
        Assert.True(srv.Start(), srv.Problem);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{cfg.ServerPort}") };
        var res = await http.GetAsync("/api/shared");
        Assert.Equal(System.Net.HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(json, await res.Content.ReadAsStringAsync());
    }
}
