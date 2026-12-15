using System.IO.Compression;
using AcEvoGps.Map.Package;

namespace AcEvoGps.App.Tests;

public class MapStoreTests : IDisposable
{
    readonly string _dir = MapDataTests.TempDir();
    readonly string _root;
    static readonly double[] Bbox = { 50.30, 6.85, 50.42, 7.05 };

    public MapStoreTests() { Directory.CreateDirectory(_dir); _root = Path.Combine(_dir, "appdata"); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    const string CalScale1 = """
        { "gameAxes": "xz", "transform": { "scale": 1, "rotationRad": 0, "mirrored": false, "tx": 0, "ty": 0 }, "projection": "EPSG:32632",
          "rmsM": 2.1, "points": [], "smVersion": "1.0", "gameVersion": "0.10.1", "created": "2026-12-15T00:00:00Z" }
        """;

    /// <summary>A real package made by the map library, written to <paramref name="outDir"/> (default: a "pkg" folder).</summary>
    string Package(string version, string? calibration = null, string? outDir = null)
    {
        string src = Path.Combine(_dir, "src-" + version);
        string map = MapDataTests.WriteSampleMap(src);
        string area = Path.Combine(src, "playable-area.json");
        File.WriteAllText(area, """{ "provisional": true, "polygon": [[50.3, 6.85], [50.3, 7.05], [50.42, 7.05]] }""");
        string nd = Path.Combine(src, "not-drivable.json");
        File.WriteAllText(nd, "[]");
        string? cal = null;
        if (calibration != null) { cal = Path.Combine(src, "calibration.json"); File.WriteAllText(cal, calibration); }
        return MapPackage.Create(outDir ?? Path.Combine(_dir, "pkg"), map, area, nd, cal, version, null, Bbox);
    }

    /// <summary>A copy of a good package with one entry replaced (text) or removed (null).</summary>
    string Altered(string zip, string entry, string? text)
    {
        string copy = Path.Combine(_dir, "bad-" + Guid.NewGuid().ToString("N") + ".zip");
        File.Copy(zip, copy);
        using var z = ZipFile.Open(copy, ZipArchiveMode.Update);
        z.GetEntry(entry)?.Delete();
        if (text != null) using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write(text);
        return copy;
    }

    [Fact]
    public void Install_and_read_back()
    {
        var store = new MapStore(_root);
        Assert.Null(store.Current());

        var m = store.Install(Package("2026.12.15-1"));

        Assert.Equal("2026.12.15-1", m.Version.ToString());
        Assert.True(File.Exists(m.MapPath));
        Assert.True(m.ProvisionalArea);
        Assert.Null(m.Calibration);
        Assert.Equal(m, store.Current());
        Assert.Null(store.ActiveCalibration());
    }

    [Fact]
    public void Newer_install_replaces_current_and_leaves_no_temp_dirs()
    {
        var store = new MapStore(_root);
        store.Install(Package("2026.12.15-1"));

        var m = store.Install(Package("2026.12.20-1"));

        Assert.Equal("2026.12.20-1", store.Current()!.Version.ToString());
        Assert.Equal(m.Version, store.Current()!.Version);
        Assert.Equal(new[] { "current" }, Directory.GetDirectories(Path.Combine(_root, "mapdata")).Select(Path.GetFileName));
    }

    [Fact]
    public void Install_rejects_bad_packages_and_keeps_current()
    {
        var store = new MapStore(_root);
        string good = Package("2026.12.15-1");
        store.Install(good);
        string newer = Package("2026.12.20-1");

        var bytes = File.ReadAllBytes(newer);
        string truncated = Path.Combine(_dir, "truncated.zip");
        File.WriteAllBytes(truncated, bytes[..(bytes.Length / 2)]);
        string manifest;
        using (var z = ZipFile.OpenRead(newer)) using (var r = new StreamReader(z.GetEntry("manifest.json")!.Open())) manifest = r.ReadToEnd();
        var bad = new[]
        {
            truncated,
            Altered(newer, "acevomap.bin", null),
            Altered(newer, "manifest.json", manifest.Replace("\"mapFileVersion\": 11", "\"mapFileVersion\": 12")),
            Altered(newer, "calibration.json", "this is not json"),
            Altered(newer, "acevomap.bin", "ETSM garbage"),
        };

        foreach (var zip in bad)
        {
            var e = Assert.Throws<InvalidDataException>(() => store.Install(zip));
            Assert.False(string.IsNullOrWhiteSpace(e.Message));
            Assert.Equal("2026.12.15-1", store.Current()!.Version.ToString());
            Assert.True(File.Exists(store.Current()!.MapPath));
        }
        Assert.Equal(new[] { "current" }, Directory.GetDirectories(Path.Combine(_root, "mapdata")).Select(Path.GetFileName));
    }

    [Fact]
    public void Bundled_package_installs_only_if_newer()
    {
        string exeDir = Path.Combine(_dir, "exe");
        Package("2026.12.15-1", outDir: Path.Combine(exeDir, "mapdata"));
        var store = new MapStore(_root);

        Assert.Equal("2026.12.15-1", store.InstallBundledIfNewer(exeDir)!.Version.ToString());
        Assert.Null(store.InstallBundledIfNewer(exeDir));   // same version: nothing to do

        store.Install(Package("2026.12.20-1"));
        Assert.Null(store.InstallBundledIfNewer(exeDir));   // older than what is installed
        Assert.Equal("2026.12.20-1", store.Current()!.Version.ToString());

        Assert.Null(new MapStore(Path.Combine(_dir, "other")).InstallBundledIfNewer(Path.Combine(_dir, "no-such-dir")));
    }

    [Fact]
    public void User_calibration_wins_over_package()
    {
        var store = new MapStore(_root);
        store.Install(Package("2026.12.15-1", CalScale1));
        Assert.Equal(1, store.Current()!.Calibration!.Transform.Scale);
        Assert.Equal(1, store.ActiveCalibration()!.Transform.Scale);

        File.WriteAllText(Path.Combine(_root, "calibration.user.json"), CalScale1.Replace("\"scale\": 1", "\"scale\": 2"));

        Assert.Equal(2, store.ActiveCalibration()!.Transform.Scale);
    }

    [Fact]
    public void PackageVersion_orders_by_date_then_n()
    {
        PackageVersion V(string s) { Assert.True(PackageVersion.TryParse(s, out var v)); return v; }

        Assert.True(V("2026.12.15-2").CompareTo(V("2026.12.15-1")) > 0);
        Assert.True(V("2026.12.15-1").CompareTo(V("2026.11.30-9")) > 0);
        Assert.True(V("2026.12.15-10").CompareTo(V("2026.12.15-9")) > 0);
        Assert.Equal("2026.12.15-1", V("2026.12.15-1").ToString());
        Assert.Equal(new DateOnly(2026, 12, 15), V("2026.12.15-1").Date);
        foreach (var bad in new[] { "x", "2026.13.01-1", "2026.12.15", "2026.12.15-0", "2026.12.15-", "", "v2026.12.15-1" })
            Assert.False(PackageVersion.TryParse(bad, out _), bad);
    }

    [Fact]
    public void Newest_picks_highest_mapdata_release()
    {
        const string json = """
            [
              { "tag_name": "v0.3.0", "draft": false, "prerelease": false,
                "assets": [ { "name": "AcEvoGps-0.3.0.exe", "browser_download_url": "https://github.com/x/y/releases/download/v0.3.0/AcEvoGps-0.3.0.exe", "size": 5 } ] },
              { "tag_name": "mapdata-2026.12.15-1", "draft": false, "prerelease": false,
                "assets": [ { "name": "acevo-mapdata-2026.12.15-1.zip", "browser_download_url": "https://github.com/x/y/releases/download/mapdata-2026.12.15-1/acevo-mapdata-2026.12.15-1.zip", "size": 157000 } ] },
              { "tag_name": "mapdata-2027.01.10-1", "draft": false, "prerelease": true,
                "assets": [ { "name": "acevo-mapdata-2027.01.10-1.zip", "browser_download_url": "https://github.com/x/y/releases/download/mapdata-2027.01.10-1/acevo-mapdata-2027.01.10-1.zip", "size": 1 } ] },
              { "tag_name": "mapdata-2026.12.20-1", "draft": false, "prerelease": false, "assets": [] },
              { "tag_name": "mapdata-2026.12.30-1", "draft": true, "prerelease": false,
                "assets": [ { "name": "acevo-mapdata-2026.12.30-1.zip", "browser_download_url": "https://github.com/x/y/releases/download/mapdata-2026.12.30-1/acevo-mapdata-2026.12.30-1.zip", "size": 1 } ] }
            ]
            """;

        var r = MapUpdate.Newest(json)!;

        Assert.Equal("2026.12.15-1", r.Version.ToString());
        Assert.Equal("mapdata-2026.12.15-1", r.Tag);
        Assert.EndsWith("/acevo-mapdata-2026.12.15-1.zip", r.AssetUrl);
        Assert.Equal(157000, r.Bytes);
        Assert.Null(MapUpdate.Newest("[]"));
        Assert.Null(MapUpdate.Newest("not json"));
    }
}
