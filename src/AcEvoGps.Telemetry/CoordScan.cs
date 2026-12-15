using System.Buffers.Binary;

namespace AcEvoGps;

/// <summary>Finds where a known world position is stored in a raw block (to locate the player's car_coordinates slot).</summary>
public static class CoordScan
{
    public static IReadOnlyList<int> FindTriples(ReadOnlySpan<byte> block, Vec3 target, float tolerance)
    {
        var hits = new List<int>();
        for (int o = 0; o + 12 <= block.Length; o += 4)
        {
            float x = BinaryPrimitives.ReadSingleLittleEndian(block[o..]);
            float y = BinaryPrimitives.ReadSingleLittleEndian(block[(o + 4)..]);
            float z = BinaryPrimitives.ReadSingleLittleEndian(block[(o + 8)..]);
            // NaN fails every comparison, so NaN values or a NaN target never match
            if (MathF.Abs(x - target.X) <= tolerance && MathF.Abs(y - target.Y) <= tolerance && MathF.Abs(z - target.Z) <= tolerance)
                hits.Add(o);
        }
        return hits;
    }
}
