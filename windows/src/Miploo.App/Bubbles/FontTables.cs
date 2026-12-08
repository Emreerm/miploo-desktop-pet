using System.Buffers.Binary;
using System.Text;

namespace Miploo.App.Bubbles;

/// <summary>A TrueType/OpenType file's table directory with bounds-checked big-endian reads. Every read past the data,
/// every table past the end of the file and every offset that does not fit throws <see cref="InvalidDataException"/>;
/// nothing reads out of range. Shared by <see cref="FontCmap"/> and <see cref="FontGlyphs"/>.</summary>
/// <remarks>Also compiled into the core tests (linked source, see Miploo.Core.Tests.csproj).</remarks>
internal sealed class FontTables
{
    private readonly byte[] _data;
    private readonly Dictionary<string, (int Offset, int Length)> _tables;

    private FontTables(byte[] data, Dictionary<string, (int Offset, int Length)> tables)
    {
        _data = data;
        _tables = tables;
    }

    /// <exception cref="InvalidDataException">Not a single TrueType/OpenType font, or a table lies past the end of the
    /// file.</exception>
    public static FontTables Read(byte[] font)
    {
        ArgumentNullException.ThrowIfNull(font);
        var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
        var file = new FontTables(font, tables);
        var version = file.U32(0);
        if (version is not (0x00010000u or 0x4F54544Fu /* OTTO */ or 0x74727565u /* true */))
        {
            throw Malformed("not a TrueType or OpenType font");
        }
        var count = file.U16(4);
        for (var i = 0; i < count; i++)
        {
            var record = 12 + 16 * i;
            var tag = Encoding.ASCII.GetString(file.Bytes(record, 4));
            var offset = file.Offset(record + 8);
            var length = file.Offset(record + 12);
            file.Require(offset, length);
            tables.TryAdd(tag, (offset, length));
        }
        return file;
    }

    /// <summary>The table <paramref name="tag"/>, or null when the font has none.</summary>
    public (int Offset, int Length)? Find(string tag) => _tables.TryGetValue(tag, out var table) ? table : null;

    /// <summary>The table <paramref name="tag"/>, at least <paramref name="minimumLength"/> bytes long.</summary>
    /// <exception cref="InvalidDataException">The font has no such table, or it is shorter.</exception>
    public (int Offset, int Length) Require(string tag, int minimumLength = 0)
    {
        if (Find(tag) is not { } table)
        {
            throw Malformed($"no {tag} table");
        }
        if (table.Length < minimumLength)
        {
            throw Malformed($"{tag} table too short");
        }
        return table;
    }

    public byte U8(long at) => Bytes(at, 1)[0];

    public sbyte S8(long at) => (sbyte)Bytes(at, 1)[0];

    public ushort U16(long at) => BinaryPrimitives.ReadUInt16BigEndian(Bytes(at, 2));

    public short S16(long at) => BinaryPrimitives.ReadInt16BigEndian(Bytes(at, 2));

    public uint U32(long at) => BinaryPrimitives.ReadUInt32BigEndian(Bytes(at, 4));

    public int S32(long at) => BinaryPrimitives.ReadInt32BigEndian(Bytes(at, 4));

    /// <summary>A 32-bit offset or length that must fit in the file.</summary>
    public int Offset(long at)
    {
        var value = U32(at);
        return value <= (uint)_data.Length ? (int)value : throw Malformed("offset past the end of the file");
    }

    /// <summary>Throws unless <paramref name="length"/> bytes from <paramref name="at"/> lie inside the file.</summary>
    public void Require(long at, long length)
    {
        if (at < 0 || length < 0 || at + length > _data.Length)
        {
            throw Malformed("data past the end of the file");
        }
    }

    public static InvalidDataException Malformed(string what) => new($"The font is malformed: {what}.");

    private ReadOnlySpan<byte> Bytes(long at, int length)
    {
        Require(at, length);
        return _data.AsSpan((int)at, length);
    }
}
