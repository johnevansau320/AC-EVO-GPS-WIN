using System.IO.Compression;
using System.Text.Json;
using AcEvoGps.Calibration;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.Map.Package;

/// <summary>The map data package the apps download: acevo-mapdata-&lt;version&gt;.zip.</summary>
public static class MapPackage
{
    public const string AttributionShort = "Map data © OpenStreetMap contributors, ODbL";
    public const string AttributionText = "Map data © OpenStreetMap contributors, available under the Open Database License (ODbL).";

    public static string Create(string outDir, string mapBinPath, string playableAreaPath, string notDrivablePath, string? calibrationPath,
        string packageVersion, DateTimeOffset? osmTimestamp, double[] bbox)
    {
        if (bbox.Length != 4) throw new ArgumentException("bbox must be [south, west, north, east]", nameof(bbox));
        MapFrame frame = ReadFrame(mapBinPath);            // validates, and the manifest's origin is the map's own
        var area = PlayableArea.Load(playableAreaPath);   // validates
        NotDrivable.Load(notDrivablePath);                 // validates
        if (calibrationPath is not null) ValidateCalibration(calibrationPath);

        var manifest = new
        {
            packageVersion,
            mapFileVersion = MapFileWriter.FileVersion,
            osmTimestamp,
            created = DateTimeOffset.UtcNow,
            bbox,
            origin = new[] { frame.E0, frame.N0 },
            playableAreaProvisional = area.Provisional,
            hasCalibration = calibrationPath is not null,
            attribution = AttributionShort,
        };
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

        Directory.CreateDirectory(outDir);
        string zipPath = Path.Combine(outDir, $"acevo-mapdata-{packageVersion}.zip");
        string part = zipPath + ".part";
        try
        {
            using (var zip = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(mapBinPath, "acevomap.bin");
                using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open())) w.Write(json);
                if (calibrationPath is not null) zip.CreateEntryFromFile(calibrationPath, "calibration.json");
                zip.CreateEntryFromFile(playableAreaPath, "playable-area.json");
                zip.CreateEntryFromFile(notDrivablePath, "not-drivable.json");
                using (var w = new StreamWriter(zip.CreateEntry("ATTRIBUTION.txt").Open()))
                    w.Write(AttributionText + "\nhttps://www.openstreetmap.org/copyright\n");
            }
            File.Move(part, zipPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(part)) File.Delete(part);
        }
        return zipPath;
    }

    static MapFrame ReadFrame(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            return MapFileReader.Read(f).Frame;
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            throw new InvalidDataException($"{path} is not a readable acevomap.bin: {e.Message}", e);
        }
    }

    static void ValidateCalibration(string path)
    {
        CalibrationData? c;
        try { c = CalibrationFile.Load(path); }
        catch (JsonException e) { throw new InvalidDataException($"{path} is not a calibration file: {e.Message}", e); }
        if (c.Transform is null || c.Projection != "EPSG:32632" || !double.IsFinite(c.Transform.Scale) || c.Transform.Scale <= 0)
            throw new InvalidDataException($"{path} is not a usable calibration file (needs a transform with a positive scale, projection EPSG:32632)");
    }
}
