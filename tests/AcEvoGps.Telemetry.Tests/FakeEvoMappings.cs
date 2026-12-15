using System.Runtime.InteropServices;

namespace AcEvoGps.Tests;

/// <summary>Creates the three AC EVO mappings with test content, standing in for the game (or for another program that keeps them alive).</summary>
internal sealed class FakeEvoMappings : IDisposable
{
    readonly List<IntPtr> _handles = new();

    public FakeEvoMappings(byte[] physics, byte[] graphics, byte[] stat)
    {
        Create(EvoLayout.PhysicsName, physics);
        Create(EvoLayout.GraphicsName, graphics);
        Create(EvoLayout.StaticName, stat);
    }

    void Create(string name, byte[] content)
    {
        var h = CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, PAGE_READWRITE, 0, (uint)content.Length, name);
        if (h == IntPtr.Zero) throw new InvalidOperationException($"CreateFileMapping {name} failed: {Marshal.GetLastWin32Error()}");
        _handles.Add(h);
        var view = MapViewOfFile(h, FILE_MAP_WRITE, 0, 0, (UIntPtr)content.Length);
        Marshal.Copy(content, 0, view, content.Length);
        UnmapViewOfFile(view);
    }

    public void Dispose()
    {
        foreach (var h in _handles) CloseHandle(h);
    }

    const uint PAGE_READWRITE = 0x04, FILE_MAP_WRITE = 0x0002;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileMappingW(IntPtr hFile, IntPtr attributes, uint protect, uint sizeHigh, uint sizeLow, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr MapViewOfFile(IntPtr h, uint access, uint offHigh, uint offLow, UIntPtr bytes);

    [DllImport("kernel32.dll")]
    static extern bool UnmapViewOfFile(IntPtr address);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);
}
