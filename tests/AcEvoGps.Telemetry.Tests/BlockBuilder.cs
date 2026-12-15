using System.Buffers.Binary;
using System.Text;

namespace AcEvoGps.Tests;

/// <summary>Writes little-endian values at fixed offsets into a zeroed byte block, to fake AC EVO shared memory.</summary>
internal sealed class BlockBuilder
{
    public byte[] Bytes { get; }

    public BlockBuilder(int size) => Bytes = new byte[size];

    public BlockBuilder Int(int offset, int value) { BinaryPrimitives.WriteInt32LittleEndian(Bytes.AsSpan(offset), value); return this; }

    public BlockBuilder Float(int offset, float value) { BinaryPrimitives.WriteSingleLittleEndian(Bytes.AsSpan(offset), value); return this; }

    public BlockBuilder Floats(int offset, params float[] values)
    {
        for (int i = 0; i < values.Length; i++) Float(offset + i * 4, values[i]);
        return this;
    }

    public BlockBuilder Ascii(int offset, string value)
    {
        Encoding.ASCII.GetBytes(value).CopyTo(Bytes, offset);
        return this;
    }
}
