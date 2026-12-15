using AcEvoGps.App;

namespace AcEvoGps.App.Tests;

public class SettingsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "acevo-app-" + Guid.NewGuid().ToString("N"));
    public SettingsTests() => Directory.CreateDirectory(_dir);
    public void Dispose()
    {
        AppSettings.PathOverride = null;
        Units.Choice = "metric";
        Directory.Delete(_dir, true);
    }

    [Fact]
    public void Defaults_are_ac_evo_ones()
    {
        var s = new AppSettings();

        Assert.Equal(31388, s.ServerPort);
        Assert.Equal("FASTEST", s.RouteMode);
        Assert.Equal("metric", s.UnitSystem);
        Assert.True(s.CheckMapUpdates);
        Assert.False(s.DeveloperTools);
        Assert.True(s.ShowTraces);
        Assert.EndsWith(@"\ACEVO-GPS", AppSettings.Dir);
        Units.Choice = "metric";
        Assert.False(Units.Imperial);
        Assert.Equal("300 m", Units.Short(300));
    }

    [Fact]
    public void Old_unit_choice_game_reads_as_metric()
    {
        string p = Path.Combine(_dir, "windows_app.json");
        File.WriteAllText(p, """{ "UnitSystem": "game", "ServerPort": 40000 }""");
        AppSettings.PathOverride = p;

        var s = AppSettings.Load();

        Assert.Equal("metric", s.UnitSystem);
        Assert.Equal(40000, s.ServerPort);
    }

    [Fact]
    public void Update_check_ignores_mapdata_tags()
    {
        var current = new Version(0, 3, 0);
        string both = """
            [ { "tag_name": "mapdata-2026.12.15-1", "html_url": "https://x/m", "draft": false, "prerelease": false,
                "assets": [ { "name": "acevo-mapdata-2026.12.15-1.zip" } ] },
              { "tag_name": "v0.4.0", "html_url": "https://x/v", "draft": false, "prerelease": false,
                "assets": [ { "name": "AcEvoGps-Setup-0.4.0.exe" } ] } ]
            """;
        string onlyMaps = """[ { "tag_name": "mapdata-2026.12.15-1", "html_url": "https://x/m", "draft": false, "prerelease": false, "assets": [ { "name": "x.exe" } ] } ]""";

        Assert.Equal(new Version(0, 4, 0), UpdateCheck.FromJson(both, current)!.Latest);
        Assert.Null(UpdateCheck.FromJson(onlyMaps, current));
    }

    [Fact]
    public void Map_style_defaults_to_osm_and_survives_a_save()
    {
        string p = Path.Combine(_dir, "windows_app.json");
        AppSettings.PathOverride = p;
        Assert.Equal("osm", new AppSettings().MapStyle);

        var s = new AppSettings { MapStyle = "dark" };
        s.Save();
        Assert.Equal("dark", AppSettings.Load().MapStyle);

        File.WriteAllText(p, """{ "MapStyle": "Night" }""");
        Assert.Equal("osm", AppSettings.Load().MapStyle);
    }
}
