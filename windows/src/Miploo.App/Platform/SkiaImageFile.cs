using System.Security;
using Miploo.Core;
using SkiaSharp;

namespace Miploo.App.Platform;

/// <summary>Reads PNG, JPEG, WebP, BMP and GIF (its first frame) with the core's decoder (<see cref="RgbaImage.Load"/>,
/// Swift <c>RGBAImage(contentsOf:)</c>: the same colour handling as every stored frame), after checking the size the
/// file's header gives. The Mac's loader (<c>CGImageSourceCreateImageAtIndex</c>, RGBAImage.swift:54-85) has no size
/// limit; this one refuses more than <see cref="MaximumSide"/> pixels on a side or <see cref="MaximumPixels"/> pixels
/// in all before decoding anything, so a small file claiming a huge image cannot take the memory (a Windows
/// decision). The file is opened with read, write and delete sharing, as the core opens files. Slow: call it off the
/// UI thread.</summary>
public sealed class SkiaImageFile : IImageFile
{
    /// <summary>The longest side taken, in pixels.</summary>
    public const int MaximumSide = 16_384;

    /// <summary>The most pixels taken (64 MP: 256 MB of RGBA).</summary>
    public const long MaximumPixels = 64_000_000;

    /// <inheritdoc/>
    /// <remarks>The header is read once for the check and the whole file once more for decoding; a file replaced in
    /// between is decoded as it is then (the core's own checks still apply).</remarks>
    public RgbaImage Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var (width, height) = HeaderSize(path);
        if (width > MaximumSide || height > MaximumSide || (long)width * height > MaximumPixels)
        {
            throw new ImageTooLargeException(width, height);
        }
        return RgbaImage.Load(path);
    }

    /// <summary>The size the header gives, without decoding pixels.</summary>
    /// <exception cref="ImageError"><c>Unreadable</c>: the file cannot be opened, or no codec takes it.</exception>
    private static (int Width, int Height) HeaderSize(string path)
    {
        FileStream file;
        try
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
                                          or ArgumentException or SecurityException)
        {
            throw ImageError.Unreadable(path, error);
        }
        // The codec takes the stream over and disposes it; the outer using covers a codec that was not created.
        using (file)
        {
            if (file.Length == 0)
            {
                throw ImageError.Unreadable(path);
            }
            using var codec = SKCodec.Create(file);
            if (codec is null)
            {
                throw ImageError.Unreadable(path);
            }
            return (codec.Info.Width, codec.Info.Height);
        }
    }
}
