using System.Runtime.InteropServices;
using System.Security;
using SkiaSharp;

namespace Miploo.Core;

/// <summary>An integer rectangle in pixel coordinates, origin at the top-left.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

public enum ImageErrorKind
{
    Unreadable,
    Unwritable,
}

/// <summary>Swift <c>ImageError</c> (<c>.unreadable(String)</c> / <c>.unwritable(String)</c>).
/// <see cref="Detail"/> is the associated string: the file path, or "PNG data". Swift's <c>Equatable</c>
/// conformance has no counterpart on this exception: compare <see cref="Kind"/> and <see cref="Detail"/>.</summary>
public sealed class ImageError : Exception
{
    public ImageError(ImageErrorKind kind, string detail, Exception? innerException = null)
        : base($"Image {(kind == ImageErrorKind.Unreadable ? "unreadable" : "unwritable")}: {detail}", innerException)
    {
        Kind = kind;
        Detail = detail;
    }

    public ImageErrorKind Kind { get; }

    public string Detail { get; }

    public static ImageError Unreadable(string detail, Exception? innerException = null) =>
        new(ImageErrorKind.Unreadable, detail, innerException);

    public static ImageError Unwritable(string detail, Exception? innerException = null) =>
        new(ImageErrorKind.Unwritable, detail, innerException);
}

/// <summary>An RGBA8 pixel buffer with straight (non-premultiplied) alpha, stored row-major from the top-left.
/// Equality compares size and every pixel (the Swift struct is <c>Equatable</c>). Unlike the Swift value type
/// this is a reference type: use <see cref="Clone"/> where the Swift code relies on copy-on-assignment.</summary>
public sealed class RgbaImage : IEquatable<RgbaImage>
{
    private const int BytesPerPixel = 4;
    private const byte OpaqueThreshold = 128;

    /// <summary>Wraps <paramref name="pixels"/> (row-major RGBA, straight alpha).</summary>
    /// <remarks>Takes ownership of <paramref name="pixels"/> (no copy): the image and the caller share the array
    /// afterwards. Pass a fresh array, or <c>(byte[])other.Pixels.Clone()</c> / <see cref="Clone"/> to start from
    /// another image. Swift's <c>init(width:height:pixels:)</c> takes a value copy instead.</remarks>
    public RgbaImage(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width < 0 || height < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "RgbaImage dimensions must be non-negative");
        }
        if (pixels.LongLength != (long)width * height * BytesPerPixel)
        {
            throw new ArgumentException("RgbaImage pixel count mismatch", nameof(pixels));
        }
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public RgbaImage(int width, int height, (byte R, byte G, byte B, byte A) fill)
        : this(width, height, Filled(width, height, fill))
    {
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Row-major RGBA bytes, straight alpha.</summary>
    /// <remarks>The live buffer the image owns, not a copy: writing to it changes this image (and every holder of
    /// the same array). Code ported from Swift's <c>var copy = image</c> followed by a mutation must call
    /// <see cref="Clone"/> first.</remarks>
    public byte[] Pixels { get; }

    /// <summary>Swift <c>init(contentsOf:)</c>: loads any file the codec reads and converts it to straight-alpha
    /// sRGB RGBA8. Like ImageIO drawing into a premultiplied sRGB context, the file is decoded premultiplied
    /// into sRGB (embedded colour profiles are converted) and then un-premultiplied with the Swift rounding,
    /// so fully transparent pixels come out as (0, 0, 0, 0). The file is opened with read, write and delete
    /// sharing (<see cref="PetFolder.OpenShared"/>).</summary>
    /// <exception cref="ImageError"><c>Unreadable</c>: the file cannot be opened or read (every file-system error is
    /// wrapped, with the original as the inner exception), or does not decode.</exception>
    public static RgbaImage Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        byte[] encoded;
        try
        {
            // Shared for delete and write, so reading a pet's frame never blocks a save renaming its folder.
            encoded = PetFolder.ReadShared(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                          or NotSupportedException or ArgumentException or SecurityException)
        {
            throw ImageError.Unreadable(path, error);
        }

        // An empty file is rejected here, so the codec never sees zero bytes (Swift: ImageIO fails, .unreadable).
        if (encoded.Length == 0)
        {
            throw ImageError.Unreadable(path);
        }
        using var data = SKData.CreateCopy(encoded);
        using var codec = data is null ? null : SKCodec.Create(data);
        if (codec is null)
        {
            throw ImageError.Unreadable(path);
        }
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        var byteCount = (long)width * height * BytesPerPixel;
        if (width <= 0 || height <= 0 || byteCount > Array.MaxLength)
        {
            throw ImageError.Unreadable(path);
        }

        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb);
        var buffer = new byte[byteCount];
        if (codec.GetPixels(info, buffer) != SKCodecResult.Success)
        {
            throw ImageError.Unreadable(path);
        }
        Unpremultiply(buffer);
        return new RgbaImage(width, height, buffer);
    }

    public void WritePng(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        byte[] png;
        try
        {
            png = PngData();
        }
        catch (ImageError error)
        {
            throw ImageError.Unwritable(path, error);
        }
        try
        {
            File.WriteAllBytes(path, png);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                          or NotSupportedException or ArgumentException or SecurityException)
        {
            throw ImageError.Unwritable(path, error);
        }
    }

    /// <summary>The image as PNG bytes (straight alpha, sRGB), for writing later (for example once a lock is
    /// held). An empty image cannot be encoded, as in Swift.</summary>
    public byte[] PngData()
    {
        if (Width <= 0 || Height <= 0)
        {
            throw ImageError.Unwritable("PNG data");
        }
        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, srgb);
        var handle = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(info, handle.AddrOfPinnedObject(), Width * BytesPerPixel);
            using var encoded = pixmap.Encode(SKEncodedImageFormat.Png, 100);
            return encoded?.ToArray() ?? throw ImageError.Unwritable("PNG data");
        }
        finally
        {
            handle.Free();
        }
    }

    public (byte R, byte G, byte B, byte A) Pixel(int x, int y)
    {
        var i = Offset(x, y);
        return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    public void SetPixel(int x, int y, (byte R, byte G, byte B, byte A) c)
    {
        var i = Offset(x, y);
        Pixels[i] = c.R;
        Pixels[i + 1] = c.G;
        Pixels[i + 2] = c.B;
        Pixels[i + 3] = c.A;
    }

    /// <summary>Returns the part of the image inside <paramref name="rect"/>, clamped to the image bounds.</summary>
    public RgbaImage Cropped(PixelRect rect)
    {
        var x0 = (int)Math.Clamp((long)rect.X, 0, Width);
        var y0 = (int)Math.Clamp((long)rect.Y, 0, Height);
        var x1 = (int)Math.Min(Math.Max((long)rect.X + rect.Width, x0), Width);
        var y1 = (int)Math.Min(Math.Max((long)rect.Y + rect.Height, y0), Height);
        var rowBytes = (x1 - x0) * BytesPerPixel;
        var buffer = new byte[rowBytes * (y1 - y0)];
        for (var y = y0; y < y1; y++)
        {
            Array.Copy(Pixels, Offset(x0, y), buffer, (y - y0) * rowBytes, rowBytes);
        }
        return new RgbaImage(x1 - x0, y1 - y0, buffer);
    }

    /// <summary>Bounds of all pixels with alpha &gt;= 128, or null when there are none.</summary>
    public PixelRect? OpaqueBounds()
    {
        int minX = Width, minY = Height, maxX = -1, maxY = -1;
        for (var y = 0; y < Height; y++)
        {
            var row = y * Width * BytesPerPixel;
            for (var x = 0; x < Width; x++)
            {
                if (Pixels[row + x * BytesPerPixel + 3] < OpaqueThreshold)
                {
                    continue;
                }
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }
        if (maxX < 0)
        {
            return null;
        }
        return new PixelRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    public RgbaImage FlippedHorizontally()
    {
        var buffer = new byte[Pixels.Length];
        for (var y = 0; y < Height; y++)
        {
            var row = y * Width * BytesPerPixel;
            for (var x = 0; x < Width; x++)
            {
                Array.Copy(Pixels, row + (Width - 1 - x) * BytesPerPixel, buffer, row + x * BytesPerPixel, BytesPerPixel);
            }
        }
        return new RgbaImage(Width, Height, buffer);
    }

    /// <summary>A deep copy (Swift value-type copy semantics).</summary>
    public RgbaImage Clone() => new(Width, Height, (byte[])Pixels.Clone());

    public bool Equals(RgbaImage? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (Width == other.Width && Height == other.Height && Pixels.AsSpan().SequenceEqual(other.Pixels)));

    public override bool Equals(object? obj) => Equals(obj as RgbaImage);

    /// <summary>Size only: the pixels are mutable, so they must not feed the hash.</summary>
    public override int GetHashCode() => HashCode.Combine(Width, Height);

    public static bool operator ==(RgbaImage? left, RgbaImage? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(RgbaImage? left, RgbaImage? right) => !(left == right);

    public override string ToString() => $"RgbaImage({Width}x{Height})";

    private static byte[] Filled(int width, int height, (byte R, byte G, byte B, byte A) fill)
    {
        var count = Math.Max(0L, (long)width * height);
        var buffer = new byte[count * BytesPerPixel];
        for (long i = 0; i < buffer.LongLength; i += BytesPerPixel)
        {
            buffer[i] = fill.R;
            buffer[i + 1] = fill.G;
            buffer[i + 2] = fill.B;
            buffer[i + 3] = fill.A;
        }
        return buffer;
    }

    private int Offset(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"pixel ({x}, {y}) out of bounds");
        }
        return (y * Width + x) * BytesPerPixel;
    }

    /// <summary>Swift <c>unpremultiply</c>: <c>min(255, (c * 255 + a / 2) / a)</c> for 0 &lt; a &lt; 255.</summary>
    private static void Unpremultiply(byte[] buffer)
    {
        for (var i = 0; i < buffer.Length; i += BytesPerPixel)
        {
            int alpha = buffer[i + 3];
            if (alpha <= 0 || alpha >= 255)
            {
                continue;
            }
            for (var c = i; c < i + 3; c++)
            {
                buffer[c] = (byte)Math.Min(255, (buffer[c] * 255 + alpha / 2) / alpha);
            }
        }
    }
}
