namespace Miploo.Core.Tests;

/// <summary>Port of the Swift test generator in BehaviorEngineTests.swift.</summary>
public sealed class SplitMix64(ulong seed) : RandomSource
{
    private ulong _state = seed;

    /// <summary>A generator at the same point of the sequence (Swift copies the struct).</summary>
    public SplitMix64 Clone() => new(_state);

    public override ulong NextUInt64()
    {
        unchecked
        {
            _state += 0x9E37_79B9_7F4A_7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
            return z ^ (z >> 31);
        }
    }
}
