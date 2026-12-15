using System.Buffers.Binary;
using System.Text;

namespace AcEvoGps;

public static class EvoParser
{
    public static EvoSnapshot Parse(ReadOnlySpan<byte> physics, ReadOnlySpan<byte> graphics, ReadOnlySpan<byte> stat)
    {
        float sx = 0, sy = 0, sz = 0;
        bool anyNonZero = false;
        for (int w = 0; w < 4; w++)
        {
            int o = EvoLayout.PhysTyreContactPoint + w * 12;
            float x = F(physics, o), y = F(physics, o + 4), z = F(physics, o + 8);
            if (x != 0 || y != 0 || z != 0) anyNonZero = true;
            sx += x; sy += y; sz += z;
        }

        return new EvoSnapshot(
            PhysicsPacketId: I(physics, EvoLayout.PhysPacketId),
            Status: (EvoStatus)I(graphics, EvoLayout.GfxStatus),
            Session: (EvoSession)I(stat, EvoLayout.StatSession),
            Position: new Vec3(sx / 4, sy / 4, sz / 4),
            HasPosition: anyNonZero,
            HeadingRad: F(physics, EvoLayout.PhysHeading),
            Velocity: V(physics, EvoLayout.PhysVelocity),
            SpeedKmh: F(physics, EvoLayout.PhysSpeedKmh),
            SmVersion: S(stat, EvoLayout.StatSmVersion, EvoLayout.ShortStringLength),
            GameVersion: S(stat, EvoLayout.StatGameVersion, EvoLayout.ShortStringLength),
            Track: S(stat, EvoLayout.StatTrack, EvoLayout.StringLength),
            TrackConfiguration: S(stat, EvoLayout.StatTrackConfiguration, EvoLayout.StringLength),
            Latitude: F(stat, EvoLayout.StatLatitude),
            Longitude: F(stat, EvoLayout.StatLongitude));
    }

    static int I(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt32LittleEndian(b[o..]);
    static float F(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b[o..]);
    static Vec3 V(ReadOnlySpan<byte> b, int o) => new(F(b, o), F(b, o + 4), F(b, o + 8));

    static string S(ReadOnlySpan<byte> b, int o, int len)
    {
        var field = b.Slice(o, len);
        int nul = field.IndexOf((byte)0);
        return Encoding.ASCII.GetString(nul < 0 ? field : field[..nul]);
    }
}
