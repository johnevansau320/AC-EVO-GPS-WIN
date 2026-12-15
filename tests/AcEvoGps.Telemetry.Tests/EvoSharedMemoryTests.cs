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
