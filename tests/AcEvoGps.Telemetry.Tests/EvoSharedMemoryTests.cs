using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AcEvoGps.Tests;

public class EvoSharedMemoryTests
{
    // These tests describe the machine with AC EVO closed. xUnit 2.5 has no runtime skip, so with the game running they return early.
    static bool GameRunning => Process.GetProcessesByName("AssettoCorsaEVO").Length > 0;

    [Fact]
    public void TryOpen_returns_false_when_game_not_running()
    {
        if (GameRunning) return;

        using var m = new EvoSharedMemory();

        Assert.False(m.TryOpen());
        Assert.False(m.IsOpen);
        Assert.False(m.TryRead(out _));
    }

    static FakeEvoMappings LiveMappings() => new(
        new BlockBuilder(EvoLayout.PhysicsSize).Int(0, 5).Floats(420, 10, 1, 20, 12, 1, 20, 10, 1, 24, 12, 1, 24).Bytes,
        new BlockBuilder(EvoLayout.GraphicsSize).Int(4, (int)EvoStatus.Live).Bytes,
        new BlockBuilder(EvoLayout.StaticSize).Ascii(136, "eifel").Bytes);

    [Fact]
    public void TryOpen_refuses_mappings_kept_alive_after_the_game_exits()
    {
        if (GameRunning) return;
        using var fake = LiveMappings();
        using var m = new EvoSharedMemory(isGameRunning: () => false);

        Assert.False(m.TryOpen());
        Assert.False(m.IsOpen);
    }

    [Fact]
    public void TryRead_stops_at_once_when_the_game_exits_after_open()
    {
        if (GameRunning) return;
        using var fake = LiveMappings();
        bool running = true;
        using var m = new EvoSharedMemory(isGameRunning: () => running);

        Assert.True(m.TryOpen());
        Assert.True(m.TryRead(out var s));
        Assert.Equal(new Vec3(11, 1, 22), s.Position);
        Assert.Equal("eifel", s.Track);

        running = false;
        var sw = Stopwatch.StartNew();
        while (m.TryRead(out _) && sw.ElapsedMilliseconds < 3000) Thread.Sleep(50);

        Assert.False(m.IsOpen);
        Assert.InRange(sw.ElapsedMilliseconds, 0, 1500);
        Assert.False(m.TryOpen()); // and a fresh attach is refused while the game is gone
    }

    [Fact]
    public void TryOpen_never_creates_the_mapping()
    {
        if (GameRunning) return;

        using (var m = new EvoSharedMemory()) m.TryOpen();

        var h = Native.OpenFileMappingW(Native.FILE_MAP_READ, false, EvoLayout.PhysicsName);
        int err = Marshal.GetLastWin32Error();
        if (h != IntPtr.Zero) Native.CloseHandle(h);

        Assert.Equal(IntPtr.Zero, h);
        Assert.Equal(2, err); // ERROR_FILE_NOT_FOUND
    }
}
