namespace AcEvoGps;

/// <summary>
/// Byte offsets in AC EVO's three shared-memory blocks (pack 4, little-endian), from the community header
/// <c>ks::SPageFilePhysics</c> / <c>SPageFileGraphicEvo</c> / <c>SPageFileStaticEvo</c>. Not official Kunos documentation.
/// </summary>
public static class EvoLayout
{
    public const string PhysicsName = @"Local\acevo_pmf_physics";
    public const string GraphicsName = @"Local\acevo_pmf_graphics";
    public const string StaticName = @"Local\acevo_pmf_static";

    // sizes we map (generous; trailing bytes the game does not write read as zero)
    public const int PhysicsSize = 4096;
    public const int GraphicsSize = 8192;
    public const int StaticSize = 2048;

    // physics
    public const int PhysPacketId = 0;
    public const int PhysSpeedKmh = 28;
    public const int PhysVelocity = 32;          // float[3], m/s world
    public const int PhysHeading = 208;          // float, rad
    public const int PhysTyreContactPoint = 420; // float[4][3], world m

    // graphics
    public const int GfxPacketId = 0;
    public const int GfxStatus = 4;
    public const int GfxPlayerCarCoordinates = 3124; // float[3]; observed in free roam (docs/findings/telemetry-probe.md), not used

    // free roam, as AC EVO 0.10.1 reports it (static track / track_configuration)
    public const string FreeRoamTrack = "Eifel";
    public const string FreeRoamConfiguration = "Freeroam";

    // static
    public const int StatSmVersion = 0;          // char[15]
    public const int StatGameVersion = 15;       // char[15]
    public const int StatSession = 32;           // int32
    public const int StatLongitude = 128;        // float
    public const int StatLatitude = 132;         // float
    public const int StatTrack = 136;            // char[33]
    public const int StatTrackConfiguration = 169; // char[33]

    public const int ShortStringLength = 15;
    public const int StringLength = 33;
}
