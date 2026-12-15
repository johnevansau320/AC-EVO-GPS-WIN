namespace AcEvoGps.App.Tests;

/// <summary>The files a release ships besides the code: the icons and the installer script.</summary>
public class ReleaseFilesTests
{
    static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "AcEvoGps.sln")) && !Directory.Exists(Path.Combine(d.FullName, "installer"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("the repository root was not found above the test folder");
    }

    static (int W, int H) PngSize(string path)
    {
        var b = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, b[..4]);
        int Be(int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
        return (Be(16), Be(20));
    }

    [Fact]
    public void App_icon_has_every_size()
    {
        var b = File.ReadAllBytes(Path.Combine(Root(), "src", "AcEvoGps.App", "Assets", "app.ico"));
        Assert.Equal(0, BitConverter.ToUInt16(b, 0)); Assert.Equal(1, BitConverter.ToUInt16(b, 2));
        int n = BitConverter.ToUInt16(b, 4);
        var sizes = Enumerable.Range(0, n).Select(i => b[6 + 16 * i] == 0 ? 256 : b[6 + 16 * i]).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { 16, 24, 32, 48, 64, 128, 256 }, sizes);
    }

    [Fact]
    public void Web_icons_have_their_sizes()
    {
        string web = Path.Combine(Root(), "web");
        Assert.Equal((192, 192), PngSize(Path.Combine(web, "icon-192.png")));
        Assert.Equal((512, 512), PngSize(Path.Combine(web, "icon-512.png")));
        Assert.Equal((180, 180), PngSize(Path.Combine(web, "apple-touch-icon.png")));
        Assert.Equal((32, 32), PngSize(Path.Combine(web, "favicon.png")));
    }

    [Fact]
    public void Installer_is_per_user_and_bundles_the_map()
    {
        string iss = File.ReadAllText(Path.Combine(Root(), "installer", "AcEvoGps.iss"));
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains(@"{localappdata}\Programs\AC EVO GPS", iss);
        Assert.Contains(@"{app}\mapdata", iss);
        Assert.Contains("ACEVO-GPS", iss);
        var versions = iss.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("AppVersion=", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Equal(new[] { "AppVersion={#AppVer}" }, versions);
    }

    [Fact]
    public void Version_is_one_everywhere()
    {
        string root = Root();
        var csproj = System.Xml.Linq.XDocument.Load(Path.Combine(root, "src", "AcEvoGps.App", "AcEvoGps.App.csproj"));
        Assert.Equal("1.0.0", csproj.Descendants("Version").Single().Value);
        string gradle = Path.Combine(root, "..", "ACEVO-GPS", "android", "app", "build.gradle.kts");
        if (File.Exists(gradle)) Assert.Contains("versionName = \"1.0.0\"", File.ReadAllText(gradle));
    }

    [Fact]
    public void Top_bar_is_blue()
    {
        // the owner's colour #113096 for the turn banner and the "then" box (the map's next-turn marker stays green)
        string src = File.ReadAllText(Path.Combine(Root(), "src", "AcEvoGps.App", "MainWindow.cs"));
        Assert.Equal(2, src.Split("Color.FromArgb(240, 0x11, 0x30, 0x96)").Length - 1);
        Assert.DoesNotContain("240, 18, 92, 58", src);
    }

    [Fact]
    public void Status_text_has_a_dark_back_in_both_map_styles()
    {
        string src = File.ReadAllText(Path.Combine(Root(), "src", "AcEvoGps.App", "MainWindow.cs"));
        Assert.Contains("statusText.Background = MainWindow.StatusBack(", src);
        var back = Assert.IsAssignableFrom<System.Windows.Media.SolidColorBrush>(MainWindow.StatusBack("AC EVO not running"));
        Assert.Equal(System.Windows.Media.Color.FromArgb(153, 20, 24, 32), back.Color);
        Assert.Null(MainWindow.StatusBack(""));   // no empty pill (no town within 4 km, the first seconds after a fix)
    }
}
