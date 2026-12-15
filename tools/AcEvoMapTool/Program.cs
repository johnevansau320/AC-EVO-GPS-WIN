using System.Globalization;
using System.Reflection;
using AcEvoGps;
using AcEvoGps.Map;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;
using AcEvoGps.Map.Osm;
using AcEvoGps.Map.Package;

// AcEvoMapTool: the maintainer's map pipeline. fetch (Overpass) -> build (acevomap.bin) -> info -> package (zip).
static class Program
{
    static readonly double[] DefaultBbox = { 50.30, 6.85, 50.42, 7.05 };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static int Main(string[] args)
    {
        if (args.Length == 0) return Usage();
        try
        {
            var opts = Options(args.Skip(1).ToArray(), out var positional);
            return args[0] switch
            {
                "fetch" => Fetch(opts),
                "build" => Build(opts),
                "info" when positional.Count == 1 => Info(positional[0]),
                "package" => Pack(opts),
                _ => Usage(),
            };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException
                                      or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return 1;
        }
    }

    static int Usage()
    {
        Console.Error.WriteLine("""
            AcEvoMapTool fetch   [--bbox s,w,n,e] --out data/osm/eifel.json
            AcEvoMapTool build   --osm data/osm/eifel.json [--area data/playable-area.json] [--not-drivable data/not-drivable.json] --out out/acevomap.bin
            AcEvoMapTool info    out/acevomap.bin
            AcEvoMapTool package --map out/acevomap.bin --osm data/osm/eifel.json [--calibration calibration.json] --version yyyy.MM.dd-n --out out/
                                 [--area ...] [--not-drivable ...] [--bbox s,w,n,e]
            """);
        return 2;
    }

    static Dictionary<string, string> Options(string[] args, out List<string> positional)
    {
        var d = new Dictionary<string, string>();
        positional = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} needs a value");
                d[args[i][2..]] = args[++i];
            }
            else positional.Add(args[i]);
        }
        return d;
    }

    static string Need(Dictionary<string, string> o, string key) =>
        o.TryGetValue(key, out var v) ? v : throw new ArgumentException($"--{key} is required");

    static double[] Bbox(Dictionary<string, string> o)
    {
        if (!o.TryGetValue("bbox", out var s)) return DefaultBbox;
        var parts = s.Split(',').Select(p => double.TryParse(p, NumberStyles.Float, Inv, out var v) ? v : double.NaN).ToArray();
        if (parts.Length != 4 || parts.Any(double.IsNaN) || parts[0] >= parts[2] || parts[1] >= parts[3])
            throw new ArgumentException("--bbox must be south,west,north,east in degrees, e.g. 50.30,6.85,50.42,7.05");
        return parts;
    }

    static string Version => typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0";

    // ---------------- fetch ----------------

    static int Fetch(Dictionary<string, string> o)
    {
        var b = Bbox(o);
        string outPath = Need(o, "out");
        string bbox = string.Join(",", b.Select(v => v.ToString(Inv)));
        string query = OverpassQuery.Build(b);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(330) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"acevo-gps-maptool/{Version}");
        Console.WriteLine($"Fetching OSM data for {bbox} from overpass-api.de ...");
        using var resp = http.PostAsync("https://overpass-api.de/api/interpreter",
            new FormUrlEncodedContent(new[] { KeyValuePair.Create("data", query) })).GetAwaiter().GetResult();
        if (!resp.IsSuccessStatusCode)
            throw new IOException($"Overpass answered {(int)resp.StatusCode} {resp.ReasonPhrase}");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        string tmp = outPath + ".part";
        try
        {
            using (var f = File.Create(tmp)) resp.Content.CopyToAsync(f).GetAwaiter().GetResult();
            using (var f = File.OpenRead(tmp))
            {
                var osm = OverpassReader.Read(f); // refuse to keep a truncated or error answer
                Console.WriteLine($"{osm.Nodes.Count} nodes, {osm.Ways.Count} ways, OSM data as of {osm.Timestamp:u}");
            }
            File.Move(tmp, outPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        Console.WriteLine($"Wrote {outPath} ({new FileInfo(outPath).Length / 1024} KB)");
        return 0;
    }

    // ---------------- build ----------------

    static OsmData LoadOsm(string path)
    {
        using var f = File.OpenRead(path);
        return OverpassReader.Read(f);
    }

    static int Build(Dictionary<string, string> o)
    {
        var osm = LoadOsm(Need(o, "osm"));
        var area = PlayableArea.Load(o.GetValueOrDefault("area", "data/playable-area.json"));
        var blocked = NotDrivable.Load(o.GetValueOrDefault("not-drivable", "data/not-drivable.json"));
        string outPath = Need(o, "out");
        var b = Bbox(o);
        var frame = MapFrame.ForBounds(b[0], b[1], b[2], b[3]);

        var graph = GraphBuilder.Build(osm, frame, area, blocked);
        var search = SearchContent.Build(osm, frame, area, graph);
        var background = BackgroundBuilder.Build(osm, frame, b);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        string tmpMap = outPath + ".part";
        try
        {
            using (var f = File.Create(tmpMap)) MapFileWriter.Write(f, frame, graph, search, background);
            File.Move(tmpMap, outPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpMap)) File.Delete(tmpMap);
        }

        var r = graph.Report;
        if (area.Provisional) Console.WriteLine("WARNING: the playable area is provisional (a stand-in outline). Replace it before release.");
        Console.WriteLine($"OSM: {osm.Nodes.Count} nodes, {osm.Ways.Count} ways, as of {osm.Timestamp:u}");
        Console.WriteLine($"Ways: {r.WaysKept} kept, {r.WaysBlocked} not drivable, {r.WaysOutside} outside the area, {r.RacewayWays} raceway");
        Console.WriteLine($"Graph: {graph.Nodes.Count} nodes, {graph.Edges.Count} edges, {graph.Junctions.Count} roundabouts, " +
                          $"{r.EdgesDroppedDisconnected} edges dropped as disconnected");
        Console.WriteLine($"Search: {search.Towns.Count} towns, {search.Addresses.Count} addresses, {search.Places.Count} places, {search.RoadLabels.Count} road labels");
        Console.WriteLine($"Wrote {outPath} ({new FileInfo(outPath).Length / 1024} KB), origin E {frame.E0} N {frame.N0}");
        return 0;
    }

    // ---------------- info ----------------

    static int Info(string path)
    {
        MapContents m;
        using (var f = File.OpenRead(path)) m = MapFileReader.Read(f);
        var all = m.Nodes.Concat(m.Edges.SelectMany(e => e.Points)).ToList();
        double km = m.Edges.Sum(e => e.Points.Zip(e.Points.Skip(1), (a, b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y))).Sum()) / 1000;

        Console.WriteLine($"{path}: version {m.Version}, {new FileInfo(path).Length / 1024} KB");
        Console.WriteLine($"Origin (UTM 32N): E {m.Frame.E0} N {m.Frame.N0}");
        if (all.Count > 0)
            Console.WriteLine($"Bounds: x {all.Min(p => p.X):F0}..{all.Max(p => p.X):F0}, z {all.Min(p => p.Y):F0}..{all.Max(p => p.Y):F0} m");
        Console.WriteLine($"Graph: {m.Nodes.Count} nodes, {m.Edges.Count} edges ({km:F1} km of road), {m.Junctions.Count} roundabouts, " +
                          $"{m.Edges.Count(e => (e.Flags & GraphEdge.FlagTwoWay) == 0)} one-way edges, " +
                          $"{m.Edges.Count(e => (e.Flags & GraphEdge.FlagSpeedTagged) != 0)} with a tagged speed limit");
        Console.WriteLine($"Search: {m.Towns.Count} towns, {m.Addresses.Count} addresses, {m.Places.Count} places, {m.RoadLabels.Count} road labels, " +
                          $"{m.RacewayLines.Count} raceway lines ({m.RacewayLines.Sum(l => l.Count)} points)");
        Console.WriteLine("Towns: " + string.Join(", ", m.Towns.Take(12).Select(t => t.Name)) + (m.Towns.Count > 12 ? ", ..." : ""));
        foreach (var a in m.Addresses.Take(5)) Console.WriteLine($"  address: {a.Street} {a.HouseNumber}, {a.Postcode} {a.Town}  ({a.Pos.X:F0}, {a.Pos.Y:F0})");
        foreach (var p in m.Places.Where(p => p.Kind == PlaceKind.Nordschleife))
        {
            var (lat, lon) = m.Frame.ToLatLon(p.Pos);
            Console.WriteLine($"Nordschleife: {p.Name} at ({p.Pos.X:F1}, {p.Pos.Y:F1}) = {lat:F7}, {lon:F7}");
        }
        Console.WriteLine($"Places: {string.Join(", ", m.Places.GroupBy(p => p.Kind).Select(g => $"{g.Count()} {g.Key}"))}");
        Console.WriteLine($"Areas: {m.Areas.Count} ({string.Join(", ", m.Areas.GroupBy(x => x.Kind).Select(g => $"{g.Count()} {g.Key}"))}), " +
                          $"holes {m.Areas.Sum(x => x.Holes.Count)}, {m.Areas.Sum(x => x.Outer.Count + x.Holes.Sum(h => h.Count))} points; " +
                          $"waterways {m.Waterways.Count} ({string.Join(", ", m.Waterways.GroupBy(x => x.Kind).Select(g => $"{g.Count()} {g.Key}"))})");
        return 0;
    }

    // ---------------- package ----------------

    static int Pack(Dictionary<string, string> o)
    {
        var b = Bbox(o);
        DateTimeOffset? osmTime = o.TryGetValue("osm", out var osmPath) ? LoadOsm(osmPath).Timestamp : null;
        string zip = MapPackage.Create(Need(o, "out"), Need(o, "map"),
            o.GetValueOrDefault("area", "data/playable-area.json"), o.GetValueOrDefault("not-drivable", "data/not-drivable.json"),
            o.GetValueOrDefault("calibration"), Need(o, "version"), osmTime, b);
        Console.WriteLine($"Wrote {zip} ({new FileInfo(zip).Length / 1024} KB){(o.ContainsKey("calibration") ? "" : " without calibration")}");
        return 0;
    }
}
