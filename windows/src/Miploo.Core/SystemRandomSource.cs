using System.Buffers.Binary;

namespace Miploo.Core;

/// <summary>Production random source backed by the thread-safe <see cref="Random.Shared"/>.</summary>
public sealed class SystemRandomSource : RandomSource
{
    public override ulong NextUInt64()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        Random.Shared.NextBytes(bytes);
        return BinaryPrimitives.ReadUInt64LittleEndian(bytes);
    }
}
