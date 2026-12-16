using AcEvoGps.Map.Build;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AcEvoGps.App.Tests;

public class MapStyleTests
{
    static readonly Dictionary<string, string> Osm = new()
    {
        ["bg"] = "#f2efe9", ["farmland"] = "#eef0d5", ["grass"] = "#cdebb0", ["forest"] = "#add19e", ["residential"] = "#e0dfdf",
        ["commercial"] = "#f2dad9", ["industrial"] = "#ebdbe8", ["parking"] = "#eeeeee", ["water"] = "#aad3df", ["building"] = "#d9d0c9",
        ["waterway"] = "#aad3df", ["road0"] = "#ffffff", ["casing0"] = "#b0b0b0", ["road1"] = "#fcd6a4", ["casing1"] = "#c08a40",
        ["road2"] = "#e892a2", ["casing2"] = "#c0506a", ["road3"] = "#ffffff", ["casing3"] = "#b0b0b0", ["text"] = "#282830", ["halo"] = "#ffffff",
    };
    static readonly Dictionary<string, string> Dark = new()
    {
        ["bg"] = "#222836", ["farmland"] = "#283040", ["grass"] = "#2a3a3a", ["forest"] = "#24382f", ["residential"] = "#30374a",
        ["commercial"] = "#3a3446", ["industrial"] = "#34344a", ["parking"] = "#38404f", ["water"] = "#1d4560", ["building"] = "#424a5c",
        ["waterway"] = "#2a5a7a", ["road0"] = "#466080", ["casing0"] = "#1a202c", ["road1"] = "#547296", ["casing1"] = "#1a202c",
        ["road2"] = "#ecbe5a", ["casing2"] = "#785418", ["road3"] = "#405876", ["casing3"] = "#1a202c", ["text"] = "#dce2ec", ["halo"] = "#0a0c14",
    };

    [Fact]
    public void Palettes_hold_the_table_values()
    {
        Assert.Equal(Osm, MapStyles.Hex(MapStyles.Osm));
        Assert.Equal(Dark, MapStyles.Hex(MapStyles.Dark));
    }

    [Fact]
    public void Unknown_style_reads_as_osm()
    {
        Assert.Same(MapStyles.Osm, MapStyles.For("x"));
        Assert.Same(MapStyles.Osm, MapStyles.For("osm"));
        Assert.Same(MapStyles.Dark, MapStyles.For("dark"));
    }

    [Fact]
    public void Ring_is_cut_at_the_near_edge()
    {
        var sq = new List<Point> { new(-50, -50), new(50, -50), new(50, 50), new(-50, 50) };
        var o = new List<Point>();

        RingClip.ClipBelow(sq, 0, o);
        Assert.Equal(4, o.Count);
        Assert.All(o, p => Assert.True(p.Y >= 0));
        Assert.Equal(2, o.Count(p => p.Y == 0));

        RingClip.ClipBelow(sq, 60, o);
        Assert.Empty(o);

        RingClip.ClipBelow(sq, -60, o);
        Assert.Equal(sq, o);
    }

    [Fact]
    public void Changing_the_palette_redraws_at_once()
    {
        Exception? err = null;
        var t = new Thread(() =>
        {
            try
            {
                var m = new MapControl { Width = 200, Height = 200 };
                Color Pixel()
                {
                    m.Measure(new Size(200, 200)); m.Arrange(new Rect(0, 0, 200, 200)); m.UpdateLayout();
                    var bmp = new RenderTargetBitmap(200, 200, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(m);
                    var px = new byte[4];
                    bmp.CopyPixels(new Int32Rect(5, 5, 1, 1), px, 4, 0);
                    return Color.FromRgb(px[2], px[1], px[0]);
                }
                Assert.Equal(Color.FromRgb(0xf2, 0xef, 0xe9), Pixel());
                m.Palette = MapStyles.Dark;
                Assert.Equal(Color.FromRgb(0x22, 0x28, 0x36), Pixel());
            }
            catch (Exception e) { err = e; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (err != null) throw new Exception(err.Message, err);
    }

    [Fact]
    public void Land_use_is_drawn_before_parks_woods_and_fields()
    {
        // residential, commercial and industrial areas enclose a town's parks, pitches and woods: those are drawn on top
        Assert.Equal(new[] { AreaKind.Residential, AreaKind.Commercial, AreaKind.Industrial, AreaKind.Farmland, AreaKind.Grass, AreaKind.Forest,
            AreaKind.Parking, AreaKind.Water, AreaKind.Building }, MapStyles.AreaDrawOrder);
    }

    [Fact]
    public void Map_is_tilted_whenever_it_follows_the_car()
    {
        // the owner's choice: tilted at any speed, stopped included; flat only to look around, drag, plan, or with no car or map
        Assert.True(MapControl.TiltsWhen(hasFix: true, hasMap: true, free: false, dragging: false, planMode: false));
        Assert.False(MapControl.TiltsWhen(hasFix: false, hasMap: true, free: false, dragging: false, planMode: false));
        Assert.False(MapControl.TiltsWhen(hasFix: true, hasMap: false, free: false, dragging: false, planMode: false));
        Assert.False(MapControl.TiltsWhen(hasFix: true, hasMap: true, free: true, dragging: false, planMode: false));
        Assert.False(MapControl.TiltsWhen(hasFix: true, hasMap: true, free: false, dragging: true, planMode: false));
        Assert.False(MapControl.TiltsWhen(hasFix: true, hasMap: true, free: false, dragging: false, planMode: true));
    }

    [Fact]
    public void Marked_roads_get_a_sign_on_the_map()
    {
        Exception? err = null;
        var t = new Thread(() =>
        {
            try
            {
                var m = new MapControl { Width = 400, Height = 400, Map = MapData.Load(MapDataTests.WriteSampleMap(MapDataTests.TempDir())) };
                m.ShowOverview(0, 0);
                m.Marks = new List<(float X, float Z, byte Kind)> { (0, 0, 0) };
                Color Pixel(int x, int y)
                {
                    m.InvalidateVisual();
                    m.Measure(new Size(400, 400)); m.Arrange(new Rect(0, 0, 400, 400)); m.UpdateLayout();
                    var bmp = new RenderTargetBitmap(400, 400, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(m);
                    var px = new byte[4];
                    bmp.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
                    return Color.FromRgb(px[2], px[1], px[0]);
                }
                // not drivable: a red no-entry sign (red ring, white bar across the middle)
                Assert.Equal(MapControl.NoEntryRed, Pixel(200, 200 + 10));
                Assert.Equal(Colors.White, Pixel(200, 200));
                // avoid: an amber sign
                m.Marks = new List<(float X, float Z, byte Kind)> { (0, 0, 1) };
                Assert.Equal(MapControl.AvoidAmber, Pixel(200 + 10, 200));
            }
            catch (Exception e) { err = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (err != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(err).Throw();
    }
}
