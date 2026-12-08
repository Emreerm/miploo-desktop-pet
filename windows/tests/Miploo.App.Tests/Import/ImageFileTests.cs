using System.Buffers.Binary;
using Miploo.App.Platform;
using Miploo.Core;
using SkiaSharp;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 1: <see cref="SkiaImageFile"/>, the file reader of the import window. It decodes with the
/// core's own decoder (<see cref="RgbaImage.Load"/>, Swift <c>RGBAImage(contentsOf:)</c>) after a size check made
/// from the file's header alone. The Mac's loader has no size limit; this one refuses more than
/// <see cref="SkiaImageFile.MaximumSide"/> pixels on a side or <see cref="SkiaImageFile.MaximumPixels"/> pixels in
/// all (a Windows decision).</summary>
public sealed class ImageFileTests : IDisposable
{
    private readonly ImportFiles _files = new();
    private readonly SkiaImageFile _reader = new();

    public void Dispose() => _files.Dispose();

    public static TheoryData<string> EncodedFormats => ["png", "jpeg", "webp"];

    [Theory]
    [MemberData(nameof(EncodedFormats))]
    public void ReadsPngJpegAndWebP(string format)
    {
        var path = _files.WriteBytes($"sheet.{format}", Encode(format, 7, 5));

        var image = _reader.Read(path);

        Assert.Equal(7, image.Width);
        Assert.Equal(5, image.Height);
    }

    [Fact]
    public void ReadsBmp()
    {
        var image = _reader.Read(_files.WriteBytes("sheet.bmp", Bmp(3, 2)));
        Assert.Equal(3, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Equal(((byte)255, (byte)0, (byte)255, (byte)255), image.Pixel(0, 0));
    }

    [Fact]
    public void ReadsTheFirstFrameOfAGif()
    {
        var image = _reader.Read(_files.WriteBytes("sheet.gif", TwoFrameGif()));
        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        // Frame 1 is red; frame 2 would be blue.
        Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)255), image.Pixel(0, 0));
    }

    [Fact]
    public void ReadsTheSameImageAsTheCoreDecoder()
    {
        Assert.Equal(RgbaImage.Load(ImportFiles.Walk), _reader.Read(ImportFiles.Walk));
    }

    [Fact]
    public void ASideAtTheLimitIsRead()
    {
        var path = _files.Write("wide.png", new RgbaImage(SkiaImageFile.MaximumSide, 1, fill: (255, 0, 255, 255)));
        Assert.Equal(SkiaImageFile.MaximumSide, _reader.Read(path).Width);
    }

    [Fact]
    public void ASideOverTheLimitIsRefusedBeforeDecoding()
    {
        var path = _files.Write("wider.png", new RgbaImage(SkiaImageFile.MaximumSide + 1, 1, fill: (255, 0, 255, 255)));
        var error = Assert.Throws<ImageTooLargeException>(() => _reader.Read(path));
        Assert.Equal(SkiaImageFile.MaximumSide + 1, error.Width);
        Assert.Equal(1, error.Height);

        var tall = _files.WriteBytes("tall.png", PngHeaderOnly(1, SkiaImageFile.MaximumSide + 1));
        Assert.Throws<ImageTooLargeException>(() => _reader.Read(tall));
    }

    [Fact]
    public void TooManyPixelsAreRefusedFromTheHeaderAlone()
    {
        // 8 001 x 8 000 = 64 008 000 pixels: under the side limit, over the pixel limit. The header claims it;
        // decoding it would need 256 MB, so only a refusal before decoding passes quickly and without the memory.
        var path = _files.WriteBytes("bomb.png", PngHeaderOnly(8_001, 8_000));
        var error = Assert.Throws<ImageTooLargeException>(() => _reader.Read(path));
        Assert.Equal(8_001, error.Width);
        Assert.Equal(8_000, error.Height);
    }

    [Fact]
    public void ExactlyTheLimitInPixelsIsNotRefusedForItsSize()
    {
        // 8 000 x 8 000 = 64 000 000: allowed by size; the header-only file then fails to decode as unreadable.
        var path = _files.WriteBytes("limit.png", PngHeaderOnly(8_000, 8_000));
        Assert.Throws<ImageError>(() => _reader.Read(path));
    }

    public static TheoryData<string> Unreadable => ["text", "empty", "missing", "folder", "truncated"];

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void AFileThatIsNotAnImageIsUnreadable(string kind)
    {
        var path = kind switch
        {
            "text" => _files.WriteBytes("notes.png", "hello"u8.ToArray()),
            "empty" => _files.WriteBytes("empty.png", []),
            "missing" => _files.Missing("gone.png"),
            "folder" => Directory.CreateDirectory(_files.Missing("folder.png")).FullName,
            _ => _files.WriteBytes("cut.png", Encode("png", 40, 40)[..60]),
        };
        var error = Assert.Throws<ImageError>(() => _reader.Read(path));
        Assert.Equal(ImageErrorKind.Unreadable, error.Kind);
    }

    // MARK: - Helpers

    private static byte[] Encode(string format, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bitmap.Erase(new SKColor(255, 0, 255));
        var encoded = format switch
        {
            "png" => SKEncodedImageFormat.Png,
            "jpeg" => SKEncodedImageFormat.Jpeg,
            _ => SKEncodedImageFormat.Webp,
        };
        using var data = bitmap.Encode(encoded, 90);
        return data.ToArray();
    }

    /// <summary>A 24-bit bottom-up BMP filled with magenta.</summary>
    private static byte[] Bmp(int width, int height)
    {
        var rowBytes = (width * 3 + 3) / 4 * 4;
        var bytes = new byte[54 + rowBytes * height];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = 54 + y * rowBytes + x * 3;
                bytes[at] = 255;
                bytes[at + 1] = 0;
                bytes[at + 2] = 255;
            }
        }
        return bytes;
    }

    /// <summary>A 1 x 1 GIF89a with two frames: red, then blue.</summary>
    private static byte[] TwoFrameGif() =>
    [
        .."GIF89a"u8,
        1, 0, 1, 0, 0xF0, 0, 0, // screen 1 x 1, global table of 2 colours
        255, 0, 0, 0, 0, 255, // red, blue
        0x21, 0xF9, 4, 0, 10, 0, 0xFF, 0, // graphic control: 0.1 s, no transparency
        0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, // image 1 x 1
        2, 2, 0x44, 0x01, 0, // LZW min 2: clear, index 0, end
        0x21, 0xF9, 4, 0, 10, 0, 0xFF, 0,
        0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0,
        2, 2, 0x4C, 0x01, 0, // clear, index 1, end
        0x3B,
    ];

    /// <summary>A PNG signature and an IHDR claiming <paramref name="width"/> x <paramref name="height"/>, then an
    /// empty IDAT and IEND: the header is valid, the pixels are missing.</summary>
    private static byte[] PngHeaderOnly(int width, int height)
    {
        var bytes = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        Chunk(bytes, "IHDR", header);
        Chunk(bytes, "IDAT", []);
        Chunk(bytes, "IEND", []);
        return [.. bytes];
    }

    private static void Chunk(List<byte> bytes, string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        bytes.AddRange(length);
        var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        bytes.AddRange(body);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body));
        bytes.AddRange(crc);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFF_FFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB8_8320u : crc >> 1;
            }
        }
        return ~crc;
    }
}
