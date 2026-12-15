namespace AcEvoGps.Tests;

public class CoordScanTests
{
    [Fact]
    public void FindTriples_finds_triple_at_offset()
    {
        var block = new BlockBuilder(8192).Floats(1236, 100.5f, 5.2f, -199.1f).Bytes;

        var hits = CoordScan.FindTriples(block, new Vec3(100, 5, -200), 2f);

        Assert.Equal(new[] { 1236 }, hits);
    }

    [Fact]
    public void FindTriples_ignores_far_values()
    {
        var block = new BlockBuilder(8192).Floats(1236, 100, 5, -150).Bytes;

        Assert.Empty(CoordScan.FindTriples(block, new Vec3(100, 5, -200), 2f));
    }

    [Fact]
    public void FindTriples_ignores_NaN()
    {
        var block = new BlockBuilder(8192).Floats(1236, float.NaN, float.NaN, float.NaN).Bytes;

        Assert.Empty(CoordScan.FindTriples(block, new Vec3(float.NaN, float.NaN, float.NaN), 2f));
    }
}
