using Miploo.Core;

namespace Miploo.App.Platform;

/// <summary>Reads an image file the user chose or dropped (Swift <c>RGBAImage(contentsOf:)</c>, called from
/// <c>LoadedSheet.load</c>). Slow: call it off the UI thread.</summary>
public interface IImageFile
{
    /// <exception cref="ImageError"><c>Unreadable</c>: the file cannot be opened, read or decoded.</exception>
    /// <exception cref="ImageTooLargeException">The header says the image is larger than the reader takes.</exception>
    RgbaImage Read(string path);
}

/// <summary>The image's header asks for more pixels than <see cref="SkiaImageFile"/> takes; nothing was decoded.</summary>
public sealed class ImageTooLargeException : Exception
{
    public ImageTooLargeException(int width, int height)
        : base($"The image is {width} x {height} pixels, more than the import window takes.")
    {
        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }
}
