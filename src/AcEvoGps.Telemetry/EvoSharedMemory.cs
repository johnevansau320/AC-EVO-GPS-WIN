using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: InternalsVisibleTo("AcEvoGps.Telemetry.Tests")]

namespace AcEvoGps;

/// <summary>
/// Read-only attach to AC EVO's three shared-memory blocks. Never creates them: <see cref="TryOpen"/> is false until the game has.
/// A mapping we hold stays alive after the game exits (frozen), so <see cref="TryRead"/> also checks, once a second, that the game
/// process still runs, and lets go of the mappings when it does not; call <see cref="TryOpen"/> again to re-attach.
/// </summary>
public sealed class EvoSharedMemory : IDisposable
{
    public const string ProcessName = "AssettoCorsaEVO";

    sealed class View
    {
        public IntPtr Handle, Address;
        public int Length;          // bytes we may read (min of the region and our block size)
        public byte[] Buffer = Array.Empty<byte>();
    }

    View? _phys, _gfx, _stat;
    long _lastProcessCheck;
    readonly Func<bool> _isGameRunning;

    /// <param name="isGameRunning">Whether AC EVO runs; defaults to looking for the <see cref="ProcessName"/> process (tests pass their own).</param>
    public EvoSharedMemory(Func<bool>? isGameRunning = null) =>
        _isGameRunning = isGameRunning ?? (() => Process.GetProcessesByName(ProcessName).Length > 0);

    public bool IsOpen => _phys != null;

    /// <summary>The last graphics block read by <see cref="TryRead"/> (for offset scans).</summary>
    public ReadOnlySpan<byte> RawGraphics => _gfx is null ? ReadOnlySpan<byte>.Empty : _gfx.Buffer;

    public bool TryOpen()
    {
        if (IsOpen) return true;
        // another program (SimHub, a second tool) can keep the mappings alive after the game exits: frozen data, not a game
        if (!_isGameRunning()) return false;
        var p = OpenView(EvoLayout.PhysicsName, EvoLayout.PhysicsSize);
        var g = p is null ? null : OpenView(EvoLayout.GraphicsName, EvoLayout.GraphicsSize);
        var s = g is null ? null : OpenView(EvoLayout.StaticName, EvoLayout.StaticSize);
        if (p is null || g is null || s is null)
        {
            Close(p); Close(g); Close(s);
            return false;
        }
        (_phys, _gfx, _stat) = (p, g, s);
        _lastProcessCheck = Environment.TickCount64;
        return true;
    }

    public bool TryRead(out EvoSnapshot snapshot)
    {
        snapshot = null!;
        if (!IsOpen) return false;

        long now = Environment.TickCount64;
        if (now - _lastProcessCheck >= 1000)
        {
            _lastProcessCheck = now;
            if (!_isGameRunning()) { Dispose(); return false; }
        }

        View phys = _phys!, gfx = _gfx!, stat = _stat!;
        try
        {
            // torn-read guard: the physics packet id must be the same before and after the copy
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int before = Marshal.ReadInt32(phys.Address, EvoLayout.PhysPacketId);
                Copy(phys); Copy(gfx); Copy(stat);
                int after = Marshal.ReadInt32(phys.Address, EvoLayout.PhysPacketId);
                if (before == after && BinaryPrimitives.ReadInt32LittleEndian(phys.Buffer) == after) break;
            }
            snapshot = EvoParser.Parse(phys.Buffer, gfx.Buffer, stat.Buffer);
            return true;
        }
        catch (Exception e) when (e is AccessViolationException or SEHException)
        {
            Dispose();
            return false;
        }
    }

    public void Dispose()
    {
        Close(_phys); Close(_gfx); Close(_stat);
        _phys = _gfx = _stat = null;
    }

    static View? OpenView(string name, int size)
    {
        var h = Native.OpenFileMappingW(Native.FILE_MAP_READ, false, name);
        if (h == IntPtr.Zero) return null;
        var a = Native.MapViewOfFile(h, Native.FILE_MAP_READ, 0, 0, UIntPtr.Zero); // whole mapping, whatever size the game made it
        if (a == IntPtr.Zero) { Native.CloseHandle(h); return null; }
        Native.VirtualQuery(a, out var info, (UIntPtr)Marshal.SizeOf<Native.MEMORY_BASIC_INFORMATION>());
        int region = (int)Math.Min((ulong)info.RegionSize, int.MaxValue);
        return new View { Handle = h, Address = a, Length = Math.Min(region, size), Buffer = new byte[size] };
    }

    static void Copy(View v) => Marshal.Copy(v.Address, v.Buffer, 0, v.Length);

    static void Close(View? v)
    {
        if (v is null) return;
        if (v.Address != IntPtr.Zero) Native.UnmapViewOfFile(v.Address);
        if (v.Handle != IntPtr.Zero) Native.CloseHandle(v.Handle);
    }
}
