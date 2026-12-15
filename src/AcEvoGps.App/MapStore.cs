using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AcEvoGps.Calibration;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App;

/// <summary>A map data package version, "2026.12.15-1": the build date and the build number of that day.</summary>
public sealed record PackageVersion(DateOnly Date, int N) : IComparable<PackageVersion>
{
    static readonly Regex Pattern = new(@"^(\d{4}\.\d{2}\.\d{2})-([1-9]\d{0,5})$", RegexOptions.CultureInvariant);

    public static bool TryParse(string? s, out PackageVersion v)
    {
        v = new PackageVersion(default, 0);
        var m = Pattern.Match(s ?? "");
        if (!m.Success || !DateOnly.TryParseExact(m.Groups[1].Value, "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
        v = new PackageVersion(d, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        return true;
    }

    public int CompareTo(PackageVersion? other) => other is null ? 1 : Date != other.Date ? Date.CompareTo(other.Date) : N.CompareTo(other.N);

    public override string ToString() => Date.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture) + "-" + N.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The map data package installed in the app's folder.</summary>
public sealed record InstalledMap(PackageVersion Version, string Dir, string MapPath, CalibrationData? Calibration, bool ProvisionalArea,
    DateTimeOffset? OsmTimestamp);

/// <summary>
/// Installs map data packages (acevo-mapdata-&lt;version&gt;.zip) into <c>&lt;root&gt;\mapdata\current</c>. A package is checked completely
/// before it replaces the installed one, so a broken, foreign or too new package never leaves the app without its map.
/// </summary>
public sealed class MapStore
{
    public const int MapFileVersion = 12;
    static readonly string[] PackageFiles = { "acevomap.bin", "manifest.json", "playable-area.json", "not-drivable.json", "calibration.json", "ATTRIBUTION.txt" };

    readonly string root;
    public MapStore(string root) { this.root = root; }

    string MapDataDir => Path.Combine(root, "mapdata");
    string CurrentDir => Path.Combine(MapDataDir, "current");
    public string UserCalibrationPath => Path.Combine(root, "calibration.user.json");

    /// <summary>The installed package, or null when there is none (or it cannot be read).</summary>
    public InstalledMap? Current()
    {
        try { return File.Exists(Path.Combine(CurrentDir, "manifest.json")) ? Describe(CurrentDir) : null; }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>Checks the package and makes it the installed one. Throws <see cref="InvalidDataException"/> with a message for the user
    /// (and leaves the installed package as it was) when the file is not a usable package.</summary>
    public InstalledMap Install(string zipPath)
    {
        string name = Path.GetFileName(zipPath);
        Directory.CreateDirectory(MapDataDir);
        string tmp = Path.Combine(MapDataDir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            try
            {
                using var zip = ZipFile.OpenRead(zipPath);
                if (zip.GetEntry("manifest.json") == null) throw new InvalidDataException($"{name} is not a map data package (it has no manifest.json).");
                if (zip.GetEntry("acevomap.bin") == null) throw new InvalidDataException($"{name} is not a map data package (it has no acevomap.bin).");
                Directory.CreateDirectory(tmp);
                foreach (var f in PackageFiles)
                    if (zip.GetEntry(f) is { } entry) entry.ExtractToFile(Path.Combine(tmp, f));
            }
            catch (Exception e) when (e is not InvalidDataException && (e is IOException or UnauthorizedAccessException or NotSupportedException))
            {
                throw new InvalidDataException($"{name} could not be read as a zip file: {e.Message}", e);
            }
            catch (InvalidDataException e) when (!e.Message.Contains(name))
            {
                throw new InvalidDataException($"{name} is damaged or not a zip file ({e.Message}). Download it again.", e);
            }
            var installed = Describe(tmp);   // the manifest, the calibration
            try
            {
                using var fs = File.OpenRead(Path.Combine(tmp, "acevomap.bin"));
                MapFileReader.Read(fs);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                throw new InvalidDataException($"The map in {name} is damaged ({e.Message}). Download it again.", e);
            }
            Swap(tmp);
            return installed with { Dir = CurrentDir, MapPath = Path.Combine(CurrentDir, "acevomap.bin") };
        }
        finally
        {
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (IOException) { }
        }
    }

    /// <summary>Installs the newest package shipped next to the app (<c>exeDir\mapdata\acevo-mapdata-*.zip</c>) when it is newer than the
    /// installed one; returns it, or null when there is nothing newer.</summary>
    public InstalledMap? InstallBundledIfNewer(string exeDir)
    {
        string dir = Path.Combine(exeDir, "mapdata");
        if (!Directory.Exists(dir)) return null;
        var newest = Directory.EnumerateFiles(dir, "acevo-mapdata-*.zip")
            .Select(f => (File: f, Ok: PackageVersion.TryParse(Path.GetFileNameWithoutExtension(f)["acevo-mapdata-".Length..], out var v), V: v))
            .Where(x => x.Ok).OrderByDescending(x => x.V).FirstOrDefault();
        if (newest.File == null) return null;
        var cur = Current();
        if (cur != null && cur.Version.CompareTo(newest.V) >= 0) return null;
        return Install(newest.File);
    }

    /// <summary>The calibration in use: the one made in the app (calibration.user.json), else the installed package's, else none.</summary>
    public CalibrationData? ActiveCalibration() => TryCalibration(UserCalibrationPath) ?? Current()?.Calibration;

    InstalledMap Describe(string dir)
    {
        PackageVersion version; bool provisional; DateTimeOffset? osmTime = null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
            var r = doc.RootElement;
            int fileVersion = r.TryGetProperty("mapFileVersion", out var fv) && fv.ValueKind == JsonValueKind.Number ? fv.GetInt32() : 0;
            if (fileVersion > MapFileVersion) throw new InvalidDataException($"This map data needs a newer version of AC EVO GPS (map file version {fileVersion}). Update the app.");
            if (fileVersion != MapFileVersion) throw new InvalidDataException($"This map data is not for this version of AC EVO GPS (map file version {fileVersion}).");
            if (!r.TryGetProperty("packageVersion", out var pv) || pv.ValueKind != JsonValueKind.String || !PackageVersion.TryParse(pv.GetString(), out version))
                throw new InvalidDataException("The map data package has no valid version in its manifest.");
            provisional = r.TryGetProperty("playableAreaProvisional", out var pa) && pa.ValueKind == JsonValueKind.True;
            if (r.TryGetProperty("osmTimestamp", out var ot) && ot.ValueKind == JsonValueKind.String && ot.TryGetDateTimeOffset(out var t)) osmTime = t;
        }
        catch (JsonException e) { throw new InvalidDataException("The map data package's manifest.json is damaged: " + e.Message, e); }
        CalibrationData? cal = null;
        string calPath = Path.Combine(dir, "calibration.json");
        if (File.Exists(calPath))
            cal = TryCalibration(calPath) ?? throw new InvalidDataException("The map data package's calibration.json is damaged.");
        return new InstalledMap(version, dir, Path.Combine(dir, "acevomap.bin"), cal, provisional, osmTime);
    }

    /// <summary>A usable calibration file (EPSG:32632, a positive finite scale), or null.</summary>
    static CalibrationData? TryCalibration(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var c = CalibrationFile.Load(path);
            var t = c.Transform;
            bool ok = t != null && c.Projection == "EPSG:32632" && double.IsFinite(t.Scale) && t.Scale > 0 && double.IsFinite(t.RotationRad)
                && double.IsFinite(t.Tx) && double.IsFinite(t.Ty);
            return ok ? c : null;
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidDataException or NotSupportedException) { return null; }
    }

    /// <summary>tmp becomes current; the old current is kept as previous until the move has worked, then deleted.</summary>
    void Swap(string tmp)
    {
        string previous = Path.Combine(MapDataDir, "previous");
        if (Directory.Exists(previous)) Directory.Delete(previous, true);
        bool hadCurrent = Directory.Exists(CurrentDir);
        if (hadCurrent) Directory.Move(CurrentDir, previous);
        try { Directory.Move(tmp, CurrentDir); }
        catch
        {
            if (hadCurrent) Directory.Move(previous, CurrentDir);
            throw;
        }
        try { if (hadCurrent) Directory.Delete(previous, true); } catch (IOException) { /* removed next time */ }
    }
}
