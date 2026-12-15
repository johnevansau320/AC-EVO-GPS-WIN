using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace AcEvoGps.App;

/// <summary>A map data package published as a GitHub release asset.</summary>
public sealed record MapRelease(PackageVersion Version, string Tag, string AssetUrl, long Bytes);

/// <summary>
/// Finds new map data on the project's GitHub releases (tags <c>mapdata-&lt;version&gt;</c>, asset <c>acevo-mapdata-&lt;version&gt;.zip</c>)
/// and downloads it when the user asks. Installing is always the user's choice.
/// </summary>
public static class MapUpdate
{
    static string ReleasesUrl => "https://api.github.com/repos/" + UpdateCheck.Repo + "/releases?per_page=30";

    /// <summary>The newest published map data release in a GitHub release list, or null. Drafts, pre-releases and releases without
    /// their package are skipped.</summary>
    public static MapRelease? Newest(string releasesJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(releasesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            MapRelease? best = null;
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.ValueKind != JsonValueKind.Object) continue;
                if (r.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) continue;
                if (r.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) continue;
                string tag = r.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
                if (!tag.StartsWith("mapdata-", StringComparison.Ordinal) || !PackageVersion.TryParse(tag["mapdata-".Length..], out var v)) continue;
                if (!r.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
                string want = $"acevo-mapdata-{v}.zip";
                foreach (var a in assets.EnumerateArray())
                {
                    if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String || n.GetString() != want) continue;
                    string url = a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString()! : "";
                    if (!url.StartsWith("https://github.com/", StringComparison.Ordinal)) continue;
                    long size = a.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var sz) ? sz : 0;
                    if (best == null || v.CompareTo(best.Version) > 0) best = new MapRelease(v, tag, url, size);
                }
            }
            return best;
        }
        catch (JsonException) { return null; }
    }

    static HttpClient Client(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ACEVO-GPS-Windows/" + UpdateCheck.CurrentText);
        return http;
    }

    /// <summary>The newest map data release on GitHub (null when there is none); throws when GitHub cannot be reached.</summary>
    public static async Task<MapRelease?> CheckAsync(CancellationToken ct)
    {
        using var http = Client(TimeSpan.FromSeconds(10));
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return Newest(await http.GetStringAsync(ReleasesUrl, ct));
    }

    /// <summary>Downloads the package to the temp folder and returns its path. <paramref name="progress"/> gets 0..1.</summary>
    public static async Task<string> DownloadAsync(MapRelease release, IProgress<double>? progress, CancellationToken ct)
    {
        if (!release.AssetUrl.StartsWith("https://github.com/", StringComparison.Ordinal)) throw new InvalidDataException("Map data can only be downloaded from GitHub.");
        string path = Path.Combine(Path.GetTempPath(), $"acevo-mapdata-{release.Version}.zip"), part = path + ".part";
        using var http = Client(TimeSpan.FromMinutes(10));
        try
        {
            using (var resp = await http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? release.Bytes;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(part);
                var buf = new byte[81920]; long have = 0; int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    have += n;
                    if (have > 200_000_000) throw new InvalidDataException("The map data download is far too large.");
                    if (total > 0) progress?.Report(Math.Min(1.0, (double)have / total));
                }
            }
            File.Move(part, path, overwrite: true);
            return path;
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    }
}

/// <summary>The map data of the main window: loading it at start, installing a package, and the daily check for new map data.</summary>
public sealed partial class MainWindow
{
    const string NoMapText = "No map data — Settings > Map data > Install from file";
    readonly MapStore mapStore = new(AppSettings.DataDir);
    InstalledMap? installedMap;
    MapRelease? mapRelease;
    readonly DispatcherTimer mapUpdateTimer = new() { Interval = TimeSpan.FromHours(6) };

    /// <summary>Installs a newer package shipped with the app, then loads the installed map.</summary>
    async Task LoadMapAsync()
    {
        try { await Task.Run(() => mapStore.InstallBundledIfNewer(AppContext.BaseDirectory)); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { Toast("The map data shipped with the app could not be installed: " + e.Message); }
        var im = mapStore.Current();
        if (im == null) { ShowNoMap(NoMapText); return; }
        try
        {
            var m = await Task.Run(() => MapData.Load(im.MapPath));
            installedMap = im;
            UseMap(m);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShowNoMap("The installed map data cannot be read (" + e.Message + ") — Settings > Map data > Install from file");
        }
    }

    void ShowNoMap(string text) { SetBannerMessage(text); mapView.EmptyText = "No map data"; mapView.InvalidateVisual(); }

    void InstallMapFromFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Install map data", CheckFileExists = true,
            Filter = "AC EVO GPS map data (acevo-mapdata-*.zip)|acevo-mapdata-*.zip|Zip files (*.zip)|*.zip",
        };
        if (dlg.ShowDialog(this) == true) _ = InstallMapPackageAsync(dlg.FileName);
    }

    /// <summary>Installs a package and switches to its map. A package that cannot be used is explained and the loaded map stays.</summary>
    async Task<bool> InstallMapPackageAsync(string zip)
    {
        try
        {
            var im = await Task.Run(() => mapStore.Install(zip));
            var m = await Task.Run(() => MapData.Load(im.MapPath));
            installedMap = im;
            UseMap(m);
            SetMapRelease(mapRelease, announce: false);
            Toast("Map data " + im.Version + " installed");
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Dlg.Message(this, "Map data not installed", e.Message, ("OK", null, true));
            return false;
        }
    }

    void StartMapUpdateChecks()
    {
        mapUpdateTimer.Tick += async (_, _) => await AutoCheckMapAsync();
        mapUpdateTimer.Start();
        _ = Task.Run(async () => { await Task.Delay(25_000); await Dispatcher.InvokeAsync(AutoCheckMapAsync); });
    }

    async Task AutoCheckMapAsync()
    {
        if (!cfg.CheckMapUpdates) return;
        long now = DateTime.UtcNow.Ticks;
        if (now - cfg.LastMapCheckUtc < TimeSpan.FromHours(20).Ticks) return;
        try
        {
            var r = await MapUpdate.CheckAsync(CancellationToken.None);
            cfg.LastMapCheckUtc = now; cfg.Save();
            SetMapRelease(r, announce: true);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { /* offline: try again later */ }
    }

    /// <summary>Remembers a release only when it is newer than the installed map and not skipped; announces a new one once.</summary>
    void SetMapRelease(MapRelease? r, bool announce)
    {
        if (r != null && installedMap != null && r.Version.CompareTo(installedMap.Version) <= 0) r = null;
        if (r != null && r.Version.ToString() == cfg.SkippedMapVersion) r = null;
        bool isNew = r != null && mapRelease?.Version != r.Version;
        mapRelease = r;
        if (r != null && announce && isNew) Toast($"New map data {r.Version} — Settings to install");
    }

    string MapStatusText()
    {
        var im = installedMap;
        var sb = new StringBuilder(im == null ? "No map data installed." : "Map data " + im.Version);
        if (im != null)
        {
            if (im.OsmTimestamp is { } t) sb.Append(", OpenStreetMap data of ").Append(t.ToString("d MMM yyyy", CultureInfo.InvariantCulture));
            sb.Append('.');
            if (im.ProvisionalArea) sb.Append(" The free-roam boundary is still provisional.");
            if (mapStore.ActiveCalibration() == null) sb.Append(" No calibration yet, so the car's position cannot be shown.");
        }
        if (mapRelease != null) sb.Append($"\nNew map data {mapRelease.Version} is available" + (mapRelease.Bytes > 0 ? $" ({mapRelease.Bytes / 1024.0 / 1024.0:0.0} MB)." : "."));
        return sb.ToString();
    }
}
