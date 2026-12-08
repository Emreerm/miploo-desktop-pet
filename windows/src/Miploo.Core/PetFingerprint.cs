namespace Miploo.Core;

/// <summary>What a pet folder's <c>pet.json</c> looked like at one moment: its bytes, modification time and
/// (where available) file number. Every write to a pet (<c>SaveAction</c>, which also covers new exclusions,
/// <c>SetScale</c>, <c>RemoveAction</c>) rewrites <c>pet.json</c> atomically, so an unchanged fingerprint means the
/// stored pet is unchanged.</summary>
/// <remarks>Swift also compares the inode (<c>fileNumber</c>), which makes even a byte-identical rewrite visible.
/// This port leaves <see cref="FileNumber"/> null and instead guarantees that each rewrite of <c>pet.json</c>
/// carries a modification time later than the file it replaces (<c>PetStore</c> bumps it when the clock or the
/// file system's time precision would repeat it).</remarks>
public sealed class PetFingerprint : IEquatable<PetFingerprint>
{
    private readonly byte[]? _manifest;

    public PetFingerprint(byte[]? manifest, DateTime? modified, ulong? fileNumber)
    {
        _manifest = manifest is null ? null : (byte[])manifest.Clone();
        Modified = modified;
        FileNumber = fileNumber;
    }

    /// <summary>The bytes of <c>pet.json</c>; null when it is missing or unreadable.</summary>
    public IReadOnlyList<byte>? Manifest => _manifest;

    /// <summary>Last write time (UTC, full tick precision); null when <c>pet.json</c> is missing.</summary>
    public DateTime? Modified { get; }

    /// <summary>The file's identity on its volume. Not read by this port (always null); kept so a platform
    /// layer can supply one.</summary>
    public ulong? FileNumber { get; }

    /// <summary>True when the pet must be loaded again: nothing was attempted yet, or the folder changed since.</summary>
    public bool Changed(PetFingerprint? since) => !Equals(since);

    public bool Equals(PetFingerprint? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (Modified?.Ticks == other.Modified?.Ticks
                && FileNumber == other.FileNumber
                && (_manifest is null
                    ? other._manifest is null
                    : other._manifest is not null && _manifest.AsSpan().SequenceEqual(other._manifest))));

    public override bool Equals(object? obj) => Equals(obj as PetFingerprint);

    public override int GetHashCode() => HashCode.Combine(Modified?.Ticks, FileNumber, _manifest?.Length);
}
