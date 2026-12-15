namespace AcEvoGps;

public readonly record struct Vec3(float X, float Y, float Z);

/// <summary>Game-loop state (graphics <c>status</c>).</summary>
public enum EvoStatus { Off = 0, Replay = 1, Live = 2, Pause = 3 }

/// <summary>Session type (static <c>session</c>).</summary>
public enum EvoSession { Unknown = -1, TimeAttack = 0, Race = 1, HotStint = 2, Cruise = 3 }

/// <summary>One read of the three AC EVO blocks, reduced to what navigation needs.</summary>
/// <param name="Position">Player car world position: the mean of the four tyre contact points.</param>
/// <param name="HasPosition">False when the contact points are all zero (menus, loading).</param>
/// <param name="HeadingRad">Zero along +Z, increasing towards -X: heading = atan2(-vx, vz). World units are metres, Y is up.</param>
public sealed record EvoSnapshot(
    int PhysicsPacketId,
    EvoStatus Status,
    EvoSession Session,
    Vec3 Position,
    bool HasPosition,
    float HeadingRad,
    Vec3 Velocity,
    float SpeedKmh,
    string SmVersion,
    string GameVersion,
    string Track,
    string TrackConfiguration,
    float Latitude,
    float Longitude);
