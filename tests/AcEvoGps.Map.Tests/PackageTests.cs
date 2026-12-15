using System.IO.Compression;
using System.Text.Json;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;
using AcEvoGps.Map.Package;

namespace AcEvoGps.Map.Tests;

public class PackageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "acevo-pkg-" + Guid.NewGuid().ToString("N"));
    public PackageTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    static readonly double[] Bbox = { 50.30, 6.85, 50.42, 7.05 };

    string Put(string name, string text)
    {
        string p = Path.Combine(_dir, name);
        File.WriteAllText(p, text);
        return p;
    }

    string RealMap()
    {
        var osm = new OsmBuilder()
            .Node(SearchContent.NordschleifeEntryNodeId, 500, 500, "name", "Einfahrt Touristenfahrten Nordschleife")
            .Node(1, 0, 0).Node(2, 100, 0).Way(new long[] { 1, 2 }, "highway", "residential").Build();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, OsmBuilder.Everywhere(), OsmBuilder.NoneBlocked());
        string p = Path.Combine(_dir, "acevomap.bin");
        using var f = File.Create(p);
        MapFileWriter.Write(f, OsmBuilder.Frame, g, SearchContent.Build(osm, OsmBuilder.Frame, OsmBuilder.Everywhere(), g), BackgroundData.Empty);
        return p;
    }

    [Fact]
    public void Package_rejects_a_file_that_is_not_a_map_and_leaves_no_zip()
    {
        string area = Put("playable-area.json", """{ "provisional": true, "polygon": [[50.3, 6.85], [50.3, 7.05], [50.42, 7.05]] }""");
        string nd = Put("not-drivable.json", "[]");
        string outDir = Path.Combine(_dir, "out");

        Assert.ThrowsAny<InvalidDataException>(() => MapPackage.Create(outDir, Put("bad.bin", "MAP"), area, nd, null, "2026.12.15-1", null, Bbox));
        Assert.False(Directory.Exists(outDir) && Directory.EnumerateFiles(outDir).Any());
    }

    [Fact]
    public void Package_contains_all_files_and_manifest()
    {
        string map = RealMap();
        string area = Put("playable-area.json", """{ "provisional": true, "polygon": [[50.3, 6.85], [50.3, 7.05], [50.42, 7.05]] }""");
        string nd = Put("not-drivable.json", "[]");
        var osmTime = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

        string zip = MapPackage.Create(Path.Combine(_dir, "out"), map, area, nd, null, "2026.12.15-1", osmTime, Bbox);

        Assert.Equal("acevo-mapdata-2026.12.15-1.zip", Path.GetFileName(zip));
        using var z = ZipFile.OpenRead(zip);
        Assert.Equal(new[] { "acevomap.bin", "manifest.json", "playable-area.json", "not-drivable.json", "ATTRIBUTION.txt" }.Order(),
            z.Entries.Select(e => e.FullName).Order());
        using var ms = z.GetEntry("manifest.json")!.Open();
        var m = JsonDocument.Parse(ms).RootElement;
        Assert.Equal("2026.12.15-1", m.GetProperty("packageVersion").GetString());
        Assert.Equal(12, m.GetProperty("mapFileVersion").GetInt32());
        Assert.Equal(osmTime, m.GetProperty("osmTimestamp").GetDateTimeOffset());
        Assert.Equal(Bbox, m.GetProperty("bbox").EnumerateArray().Select(e => e.GetDouble()));
        Assert.Equal(new[] { OsmBuilder.Frame.E0, OsmBuilder.Frame.N0 }, m.GetProperty("origin").EnumerateArray().Select(e => e.GetDouble()));
        Assert.True(m.GetProperty("playableAreaProvisional").GetBoolean());
        Assert.False(m.GetProperty("hasCalibration").GetBoolean());
        Assert.Equal("Map data © OpenStreetMap contributors, ODbL", m.GetProperty("attribution").GetString());
        using var at = new StreamReader(z.GetEntry("ATTRIBUTION.txt")!.Open());
        Assert.Contains("Map data © OpenStreetMap contributors, available under the Open Database License (ODbL)", at.ReadToEnd());
    }

    [Fact]
    public void Package_with_calibration_includes_it()
    {
        string map = RealMap();
        string area = Put("playable-area.json", """{ "provisional": false, "polygon": [[50.3, 6.85], [50.3, 7.05], [50.42, 7.05]] }""");
        string nd = Put("not-drivable.json", "[]");
        string cal = Put("calibration.json", """
            { "gameAxes": "xz", "transform": { "scale": 1, "rotationRad": 0, "mirrored": false, "tx": 0, "ty": 0 }, "projection": "EPSG:32632",
              "rmsM": 2.1, "points": [], "smVersion": "1.0", "gameVersion": "0.10.1", "created": "2026-12-15T00:00:00Z" }
            """);

        string zip = MapPackage.Create(Path.Combine(_dir, "out"), map, area, nd, cal, "2026.12.15-2", null, Bbox);

        using var z = ZipFile.OpenRead(zip);
        Assert.NotNull(z.GetEntry("calibration.json"));
        using var ms = z.GetEntry("manifest.json")!.Open();
        Assert.True(JsonDocument.Parse(ms).RootElement.GetProperty("hasCalibration").GetBoolean());
    }

    [Fact]
    public void Package_rejects_an_invalid_calibration()
    {
        string map = RealMap();
        string area = Put("playable-area.json", """{ "provisional": true, "polygon": [[50.3, 6.85], [50.3, 7.05], [50.42, 7.05]] }""");
        string nd = Put("not-drivable.json", "[]");

        Assert.Throws<InvalidDataException>(() => MapPackage.Create(Path.Combine(_dir, "out"), map, area, nd, Put("c1.json", "garbage"),
            "2026.12.15-1", null, Bbox));
        Assert.Throws<InvalidDataException>(() => MapPackage.Create(Path.Combine(_dir, "out"), map, area, nd, Put("c2.json", "{}"),
            "2026.12.15-1", null, Bbox));
    }
}
