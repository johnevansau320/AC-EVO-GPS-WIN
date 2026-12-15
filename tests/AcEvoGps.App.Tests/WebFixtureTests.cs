using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AcEvoGps.Map;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;
using AcEvoGps.Calibration;

namespace AcEvoGps.App.Tests;

/// <summary>
/// The web app's fixture: a small map written by the map library and what the app's C# classes make of it (search hits, routes,
/// maneuvers, raceway checks, speed limits, positions, telemetry JSON, a trip file). The JS tests in web/test must give the same
/// results, so the two apps cannot drift apart unseen. With ACEVO_WRITE_WEB_FIXTURE=1 the files are written instead of checked.
/// </summary>
public class WebFixtureTests
{
    const float North = 0f, East = MathF.PI / 2;

    /// <summary>
    /// One connected network: the T junction of <see cref="GuidanceTests"/> (an unnamed road north onto the B 258, Adenau to the west),
    /// the counter-clockwise roundabout with its L 92 exit (which runs on to the B 258's east end), a primary road with maxspeed 70 and a
    /// parallel residential road beyond it (Fastest and Scenic part there), a raceway with a service road 8 m beside it and a road
    /// across it, three towns, two addresses, two Aral stations, a car park and a café whose name holds HTML.
    /// </summary>
    internal static OsmBuilder Network() => new OsmBuilder()
        .Node(SearchContent.NordschleifeEntryNodeId, 1900, 2960, "name", "Einfahrt Touristenfahrten Nordschleife")
        // T junction J = node 2
        .Node(1, 0, -600).Node(2, 0, 0).Node(3, -3000, 0).Node(4, 1000, 0)
        .WayWithId(70, new long[] { 1, 2 }, "highway", "residential")
        .WayWithId(71, new long[] { 3, 2, 4 }, "highway", "primary", "ref", "B 258", "name", "Nürburger Straße")
        // roundabout around (0, 1000); its east exit, the L 92, runs on to node 4
        .Node(10, 0, 1030).Node(11, -30, 1000).Node(12, 0, 970).Node(13, 30, 1000)
        .Node(20, 0, 1330).Node(21, -330, 1000).Node(22, 0, 670).Node(23, 330, 1000)
        .WayWithId(80, new long[] { 10, 11, 12, 13, 10 }, "highway", "primary", "junction", "roundabout")
        .WayWithId(81, new long[] { 10, 20 }, "highway", "secondary")
        .WayWithId(82, new long[] { 11, 21 }, "highway", "secondary")
        .WayWithId(83, new long[] { 12, 22 }, "highway", "secondary")
        .WayWithId(84, new long[] { 13, 23, 4 }, "highway", "secondary", "ref", "L 92")
        // node 4 to node 5: the fast primary road and the slower residential road beside it
        .Node(5, 3000, 0).Node(50, 2000, 0).Node(51, 1200, -200).Node(52, 2800, -200)
        .WayWithId(90, new long[] { 4, 50, 5 }, "highway", "primary", "ref", "L 10", "maxspeed", "70")
        .WayWithId(91, new long[] { 4, 51, 52, 5 }, "highway", "residential", "name", "Talweg")
        // Hauptstraße in Adenau, off the B 258's west end
        .Node(60, -3000, 300)
        .WayWithId(92, new long[] { 3, 60 }, "highway", "residential", "name", "Hauptstraße")
        // the raceway along north = 3000; a service road 8 m north of it from x = -150 to the road that crosses the circuit at x = 500,
        // which comes up from the roundabout's north arm (roads the map keeps must join the network)
        .Node(100, -1000, 3000).Node(101, 0, 3000).Node(102, 1000, 3000).Node(103, 2000, 3000)
        .WayWithId(95, new long[] { 100, 101, 102, 103 }, "highway", "raceway", "name", "Nordschleife")
        .Node(110, -150, 3008).Node(111, 150, 3008).Node(122, 500, 3008)
        .WayWithId(96, new long[] { 110, 111, 122 }, "highway", "service")
        .Node(120, 500, 2500).Node(121, 500, 3500)
        .WayWithId(97, new long[] { 120, 122, 121 }, "highway", "tertiary")
        .WayWithId(98, new long[] { 20, 120 }, "highway", "tertiary")
        // towns, addresses, places
        .Node(40, -2600, 100, "place", "town", "name", "Adenau")
        .Node(41, 2000, 800, "place", "village", "name", "Nürburg")
        .Node(42, 3200, 300, "place", "hamlet", "name", "Döttinger Höhe")
        .Node(43, -2950, 250, "addr:street", "Hauptstraße", "addr:housenumber", "3", "addr:postcode", "53518", "addr:city", "Adenau")
        .Node(44, -2950, 280, "addr:street", "Hauptstraße", "addr:housenumber", "5", "addr:postcode", "53518", "addr:city", "Adenau")
        .Node(45, -2500, 50, "amenity", "fuel", "brand", "Aral")
        .Node(46, 2900, 100, "amenity", "fuel", "brand", "Aral")
        .Node(47, 1500, 2950, "amenity", "parking", "name", "Parkplatz Brünnchen")
        .Node(48, 2500, 2900, "amenity", "cafe", "name", "Café <b>&\"Ring\"")
        // the background: a forest with a clearing (a multipolygon) east of the roundabout, a house in Adenau, a lake and a stream
        .Node(600, 1200, -1800).Node(601, 1800, -1800).Node(602, 1800, -1200).Node(603, 1200, -1200)
        .Node(604, 1450, -1550).Node(605, 1550, -1550).Node(606, 1550, -1450).Node(607, 1450, -1450)
        .WayWithId(600, new long[] { 600, 601, 602 }).WayWithId(601, new long[] { 602, 603, 600 })
        .WayWithId(602, new long[] { 604, 605, 606, 607, 604 })
        .Relation(600, new[] { ("way", 600L, "outer"), ("way", 601L, "outer"), ("way", 602L, "inner") }, "type", "multipolygon", "natural", "wood")
        .Node(610, -2956, 254).Node(611, -2944, 254).Node(612, -2944, 266).Node(613, -2956, 266)
        .WayWithId(610, new long[] { 610, 611, 612, 613, 610 }, "building", "house")
        .Node(620, 2460, 1460).Node(621, 2540, 1460).Node(622, 2540, 1540).Node(623, 2460, 1540)
        .WayWithId(620, new long[] { 620, 621, 622, 623, 620 }, "natural", "water")
        .Node(630, -1000, 1500).Node(631, 0, 1520).Node(632, 1000, 1500)
        .WayWithId(630, new long[] { 630, 631, 632 }, "waterway", "stream");

    /// <summary>Way ids whose edges the JS reader must give exactly.</summary>
    static readonly long[] EdgeWays = { 70, 71, 84, 90, 91 };

    static readonly string[] Queries =
    {
        "Hauptstraße 12, Adenau", "adenau hauptstrasse 12", "hauptstr 12 adenau", "Adenau, Hauptstr. 12", "hauptstrasse 12a",
        "53518 hauptstr 14", "hauptstrasse 99 adenau", "hauptstrasse", "nurburg", "Nürburger Str", "Dottinger Hohe", "doettinger",
        "ring", "Nürburgring", "touristenfahrten", "aral", "b 258", "<b>", "hauptstrasse 5", "53518",
    };

    /// <summary>name, start x/z/heading, a probe point for the first prompt, destination, mode</summary>
    static readonly (string Name, float X, float Z, float Heading, float PX, float PZ, float TX, float TZ, string Mode)[] Routes =
    {
        ("tjunction", 0, 500, North, 0, 400, -3000, 0, "FASTEST"),
        ("roundabout", 0, -700, North, 0, -720, -330, -1000, "FASTEST"),
        ("parallel-fastest", 500, 0, East, 600, 0, 3000, 0, "FASTEST"),
        ("parallel-scenic", 500, 0, East, 600, 0, 3000, 0, "SCENIC"),
    };

    /// <summary>x, z, and whether the car is on the raceway there.</summary>
    static readonly (float X, float Z)[] RacewayPoints =
    {
        (-140, -3000), (-80, -3000), (-20, -3000), (40, -3000), (100, -3000), (140, -3000),   // on the circuit, the service road 8 m away
        (-140, -3008), (-80, -3008), (-20, -3008), (40, -3008), (100, -3008), (140, -3008),   // on the service road
        (500, -3000),                                                                          // where the road crosses the circuit
        (1500, -3006), (1500, -2994),                                                          // 6 m off the circuit, no road near
        (1500, -3030), (-500, -2970),                                                          // 30 m off the circuit
        (-900, -3000), (2100, -3000), (500, -2990),                                            // the far end, beyond the end, beside the crossing road
    };

    static readonly (float X, float Z, float Heading)[] SpeedPoints =
    {
        (1500, 0, East), (2500, 0, -East), (-1000, 0, East), (2000, 200, East), (5000, 5000, North),
    };

    static readonly (float X, float Z)[] LatLonPoints = { (0, 0), (1000, -1000), (-3000, 500), (5000, 5000), (-10000, 10000) };

    static string Dir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "web", "test"))) d = d.Parent;
        return Path.Combine(d?.FullName ?? throw new DirectoryNotFoundException("web/test not found above the test folder"), "web", "test", "fixture");
    }

    [Fact]
    public void Fixture_is_current()
    {
        // the map, written by the map library
        var osm = Network().Build();
        var area = OsmBuilder.Everywhere();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        var s = SearchContent.Build(osm, OsmBuilder.Frame, area, g);
        var bin = new MemoryStream();
        MapFileWriter.Write(bin, OsmBuilder.Frame, g, s, BackgroundBuilder.Build(osm, OsmBuilder.Frame, new[] { 50.30, 6.85, 50.42, 7.05 }));
        string tmp = Path.Combine(MapDataTests.TempDir(), "acevomap.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        File.WriteAllBytes(tmp, bin.ToArray());
        var m = MapData.Load(tmp);   // read back from the file, as the browser reads it

        string expect = Expect(m);
        string trips = TripFile.Serialize(new[]
        {
            new SavedTrip
            {
                Name = "Adenau → Nordschleife", Mode = "SCENIC", Start = new StopPoint { X = -2600, Z = -100, Name = "Adenau" },
                Stops = { new StopPoint { X = 1000, Z = 0, Name = "Selected point" }, new StopPoint { X = 2000, Z = -800, Name = "Nürburg" } },
                Dest = new StopPoint { X = 1900, Z = -2960, Name = "Nordschleife" }, LengthM = 6543.2f,
            },
            new SavedTrip { Name = "To Döttinger Höhe", Mode = "FASTEST", Dest = new StopPoint { X = 3200, Z = -300, Name = "Döttinger Höhe" }, LengthM = 0 },
        });

        string dir = Dir();
        string binPath = Path.Combine(dir, "sample.acevomap.bin"), expectPath = Path.Combine(dir, "expect.json"), tripPath = Path.Combine(dir, "sample.acevotrip");
        if (Environment.GetEnvironmentVariable("ACEVO_WRITE_WEB_FIXTURE") == "1")
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(binPath, bin.ToArray());
            File.WriteAllText(expectPath, expect, new UTF8Encoding(false));
            File.WriteAllText(tripPath, trips, new UTF8Encoding(false));
            return;
        }
        const string how = "The web fixture is out of date: run  ACEVO_WRITE_WEB_FIXTURE=1 dotnet test --filter Fixture_is_current  and commit web/test/fixture";
        Assert.True(File.Exists(binPath) && File.Exists(expectPath) && File.Exists(tripPath), how);
        // the map is compared unpacked: the compressor may pack the same bytes differently in another .NET version
        Assert.True(Inflate(File.ReadAllBytes(binPath)).AsSpan().SequenceEqual(Inflate(bin.ToArray())), how);
        Assert.True(Same(File.ReadAllText(expectPath), expect), how);
        Assert.True(Same(File.ReadAllText(tripPath), trips), how);
    }

    static bool Same(string a, string b) => a.Replace("\r\n", "\n") == b.Replace("\r\n", "\n");

    static byte[] Inflate(byte[] z)
    {
        using var src = new ZLibStream(new MemoryStream(z), CompressionMode.Decompress);
        using var o = new MemoryStream();
        src.CopyTo(o);
        return o.ToArray();
    }

    static double R(double v) => Math.Round(v, 2);

    static string Expect(MapData m)
    {
        var o = new MemoryStream();
        using (var w = new Utf8JsonWriter(o, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();

            w.WriteStartObject("counts");
            w.WriteNumber("nodes", m.NodeCount); w.WriteNumber("edges", m.EdgeCount); w.WriteNumber("towns", m.Cities.Count);
            w.WriteNumber("addresses", m.Addresses.Count); w.WriteNumber("places", m.Places.Count); w.WriteNumber("raceways", m.RacewayX.Count);
            w.WriteNumber("pois", m.Pois.Count); w.WriteNumber("roadLabels", m.RoadLabels.Count);
            w.WriteEndObject();
            w.WriteString("nordschleife", m.Nordschleife?.Name);

            w.WriteStartArray("edges");
            for (int e = 0; e < m.EdgeCount; e++)
            {
                if (!EdgeWays.Contains(m.EWayId[e])) continue;
                w.WriteStartObject();
                w.WriteNumber("edge", e); w.WriteNumber("wayId", m.EWayId[e]);
                w.WriteNumber("from", m.EFrom[e]); w.WriteNumber("to", m.ETo[e]);
                w.WriteNumber("flags", m.EFlags[e]); w.WriteNumber("grade", m.EGrade[e]); w.WriteNumber("speed", m.ESpeed[e]);
                w.WriteString("name", m.EName[e]); w.WriteString("ref", m.ERef[e]); w.WriteString("roadText", m.RoadText(e));
                w.WriteBoolean("speedTagged", m.IsSpeedTagged(e));
                w.WriteNumber("length", R(m.ELen[e]));
                w.WriteEndObject();
            }
            w.WriteEndArray();

            var search = new PlaceSearch(m);
            w.WriteStartArray("search");
            foreach (var q in Queries)
            {
                w.WriteStartObject();
                w.WriteString("query", q);
                w.WriteStartArray("hits");
                foreach (var h in search.Find(q).Take(5))
                {
                    w.WriteStartObject();
                    w.WriteString("kind", h.Kind.ToString().ToLowerInvariant()); w.WriteString("title", h.Title); w.WriteString("subtitle", h.Subtitle);
                    w.WriteNumber("x", R(h.X)); w.WriteNumber("z", R(h.Z));
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("routes");
            foreach (var c in Routes)
            {
                var r = new Router(m) { Mode = RouteMode.ByKey(c.Mode) };
                var snap = r.SnapTo(c.X, c.Z, c.Heading)!;
                int dest = r.NearestMainNode(c.TX, c.TZ);
                float remaining = m.ELen[snap.De >> 1] - snap.Along;
                var res = r.Route(snap.De, remaining, dest)!;
                var nav = new Navigator(m, r);
                nav.SetRoute(res, remaining);
                var st = nav.Update(c.PX, c.PZ, 20f, 1000);
                w.WriteStartObject();
                w.WriteString("name", c.Name); w.WriteString("mode", c.Mode);
                w.WriteStartObject("start"); w.WriteNumber("x", c.X); w.WriteNumber("z", c.Z); w.WriteNumber("heading", c.Heading); w.WriteEndObject();
                w.WriteStartObject("probe"); w.WriteNumber("x", c.PX); w.WriteNumber("z", c.PZ); w.WriteNumber("speedMps", 20); w.WriteEndObject();
                w.WriteStartObject("dest"); w.WriteNumber("x", c.TX); w.WriteNumber("z", c.TZ); w.WriteNumber("node", dest); w.WriteEndObject();
                w.WriteNumber("startDe", snap.De); w.WriteNumber("remaining", R(remaining));
                w.WriteStartArray("edges"); foreach (int de in res.Edges) w.WriteNumberValue(de); w.WriteEndArray();
                w.WriteNumber("lengthM", R(res.LengthM)); w.WriteNumber("timeS", R(res.TimeS));
                w.WriteStartArray("maneuvers");
                foreach (var mv in nav.Maneuvers)
                {
                    w.WriteStartObject();
                    w.WriteString("turn", mv.Turn.ToString()); w.WriteNumber("exitNo", mv.ExitNo);
                    w.WriteString("onto", mv.Onto); w.WriteString("towards", mv.Towards); w.WriteNumber("atM", R(mv.AtM));
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteString("speech", st.Speech);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            var rt = new Router(m);
            var det = new RacewayDetector(m, rt);
            w.WriteStartArray("raceway");
            foreach (var (x, z) in RacewayPoints)
            {
                w.WriteStartObject(); w.WriteNumber("x", x); w.WriteNumber("z", z); w.WriteBoolean("onRaceway", det.OnRaceway(x, z)); w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("speedLimits");
            foreach (var (x, z, h) in SpeedPoints)
            {
                w.WriteStartObject(); w.WriteNumber("x", x); w.WriteNumber("z", z); w.WriteNumber("heading", h); w.WriteNumber("kmh", rt.SpeedLimitAt(x, z, h)); w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("latLon");
            foreach (var (x, z) in LatLonPoints)
            {
                var (lat, lon) = m.Frame.ToLatLon(new Vec2(x, z));
                w.WriteStartObject(); w.WriteNumber("x", x); w.WriteNumber("z", z); w.WriteNumber("lat", Math.Round(lat, 7)); w.WriteNumber("lon", Math.Round(lon, 7)); w.WriteEndObject();
            }
            w.WriteEndArray();

            // the background, in file order: kind, the ring point counts, the outer ring's first point
            w.WriteStartArray("areas");
            foreach (var a in m.Areas)
            {
                w.WriteStartObject();
                w.WriteNumber("kind", (int)a.Kind);
                w.WriteStartArray("rings"); foreach (var r in a.X) w.WriteNumberValue(r.Length); w.WriteEndArray();
                w.WriteStartArray("first"); w.WriteNumberValue(R(a.X[0][0])); w.WriteNumberValue(R(a.Z[0][0])); w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("waterways");
            foreach (var (kind, xs, _) in m.Waterways) { w.WriteStartObject(); w.WriteNumber("kind", (int)kind); w.WriteNumber("points", xs.Length); w.WriteEndObject(); }
            w.WriteEndArray();
            w.WriteStartObject("palettes");
            foreach (var (name, pal) in new[] { ("osm", MapStyles.Osm), ("dark", MapStyles.Dark) })
            {
                w.WriteStartObject(name);
                foreach (var (k, v) in MapStyles.Hex(pal)) w.WriteString(k, v);
                w.WriteEndObject();
            }
            w.WriteEndObject();

            w.WriteStartObject("telemetry");
            w.WritePropertyName("driving");
            JsonDocument.Parse(TelemetryJson.From(new CarState
            {
                Connected = true, GameName = "ACEVO", Status = CarStatus.Driving, HasPosition = true,
                X = 120.5f, Y = 0, Z = -340.25f, ReportedHeadingDeg = 0.75f, SpeedKmh = 87.5f, SpeedLimitKmh = 70,
            })).WriteTo(w);
            w.WritePropertyName("noCalibration");
            JsonDocument.Parse(TelemetryJson.From(new CarState { Connected = true, GameName = "ACEVO", Status = CarStatus.NoCalibration })).WriteTo(w);
            w.WriteEndObject();

            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(o.ToArray()) + "\n";
    }
}
