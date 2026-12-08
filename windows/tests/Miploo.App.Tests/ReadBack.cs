using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Miploo.App.Tests;

/// <summary>Pixels of a bitmap read back as premultiplied BGRA8, for the rendering tests.</summary>
internal sealed class ReadBack
{
    private readonly byte[] _pixels;

    private ReadBack(byte[] pixels, int width, int height, AlphaFormat alphaFormat)
    {
        _pixels = pixels;
        Width = width;
        Height = height;
        AlphaFormat = alphaFormat;
    }

    /// <summary>The top-left <paramref name="width"/> x <paramref name="height"/> pixels.</summary>
    public ReadBack Crop(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, Height);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            Buffer.BlockCopy(_pixels, y * Width * 4, pixels, y * width * 4, width * 4);
        }
        return new ReadBack(pixels, width, height, AlphaFormat);
    }

    public ReadBack(Bitmap bitmap)
    {
        Width = bitmap.PixelSize.Width;
        Height = bitmap.PixelSize.Height;
        _pixels = new byte[Width * Height * 4];
        var handle = GCHandle.Alloc(_pixels, GCHandleType.Pinned);
        try
        {
            if (bitmap is WriteableBitmap writeable)
            {
                using var locked = writeable.Lock();
                Assert.True(locked.Format == PixelFormat.Bgra8888 || locked.Format == PixelFormat.Rgba8888,
                    $"Unexpected frame format {locked.Format}.");
                AlphaFormat = locked.AlphaFormat;
                for (var y = 0; y < Height; y++)
                {
                    Marshal.Copy(locked.Address + y * locked.RowBytes, _pixels, y * Width * 4, Width * 4);
                }
                if (locked.Format == PixelFormat.Rgba8888)
                {
                    SwapRedAndBlue();
                }
            }
            else
            {
                var format = bitmap.Format;
                Assert.True(format == PixelFormat.Bgra8888 || format == PixelFormat.Rgba8888, $"Unexpected bitmap format {format}.");
                bitmap.CopyPixels(new PixelRect(0, 0, Width, Height), handle.AddrOfPinnedObject(), _pixels.Length, Width * 4);
                if (format == PixelFormat.Rgba8888)
                {
                    SwapRedAndBlue();
                }
            }
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>Premultiplied for bitmaps; a captured window frame may be <see cref="Avalonia.Platform.AlphaFormat.Opaque"/>
    /// (its alpha byte then means nothing).</summary>
    public AlphaFormat AlphaFormat { get; } = AlphaFormat.Premul;

    public int Width { get; }

    private void SwapRedAndBlue()
    {
        for (var i = 0; i < _pixels.Length; i += 4)
        {
            (_pixels[i], _pixels[i + 2]) = (_pixels[i + 2], _pixels[i]);
        }
    }

    public int Height { get; }

    /// <summary>Premultiplied (B, G, R, A).</summary>
    public (byte B, byte G, byte R, byte A) this[int x, int y]
    {
        get
        {
            var i = (y * Width + x) * 4;
            return (_pixels[i], _pixels[i + 1], _pixels[i + 2], _pixels[i + 3]);
        }
    }
}
