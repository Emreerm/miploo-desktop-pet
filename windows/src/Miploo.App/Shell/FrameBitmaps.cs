using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>Avalonia bitmaps for a pet's frames (Swift: the <c>CGImage</c>s a <c>LoadedAction</c> keeps for both
/// facings). Frames are straight-alpha RGBA8 (<see cref="RgbaImage"/>); bitmaps are BGRA8 premultiplied, the format
/// Skia draws without a conversion on every platform.</summary>
/// <remarks>Creating a bitmap needs Avalonia's platform (the running app, or the headless platform in tests).</remarks>
public static class FrameBitmaps
{
    /// <summary>One bitmap per frame, facing right (<see cref="LoadedAction.Frames"/>) and facing left
    /// (<see cref="LoadedAction.Flipped"/>), in frame order. The caller owns and disposes them.</summary>
    public static (IReadOnlyList<Bitmap> Right, IReadOnlyList<Bitmap> Left) For(LoadedAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var right = new List<Bitmap>(action.Frames.Count);
        var left = new List<Bitmap>(action.Flipped.Count);
        try
        {
            foreach (var frame in action.Frames)
            {
                right.Add(ToBitmap(frame));
            }
            foreach (var frame in action.Flipped)
            {
                left.Add(ToBitmap(frame));
            }
        }
        catch
        {
            foreach (var bitmap in right.Concat(left))
            {
                bitmap.Dispose();
            }
            throw;
        }
        return (right, left);
    }

    /// <summary>The image as a 96-dpi bitmap (so its DIP size equals its pixel size), BGRA8 premultiplied.</summary>
    public static Bitmap ToBitmap(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var pixels = ToPremultipliedBgra(image);
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            // The constructor copies the pixels.
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                new PixelSize(image.Width, image.Height), new Vector(96, 96), image.Width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>Straight RGBA to premultiplied BGRA, each colour channel rounded to the nearest of c·a/255 (exact: c·a
    /// is never halfway between two multiples of 255). A fully transparent pixel becomes all zero; an opaque pixel
    /// keeps its colour.</summary>
    internal static byte[] ToPremultipliedBgra(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var source = image.Pixels;
        var result = new byte[source.Length];
        for (var i = 0; i < source.Length; i += 4)
        {
            var alpha = source[i + 3];
            result[i] = Premultiply(source[i + 2], alpha);
            result[i + 1] = Premultiply(source[i + 1], alpha);
            result[i + 2] = Premultiply(source[i], alpha);
            result[i + 3] = alpha;
        }
        return result;
    }

    internal static byte Premultiply(byte channel, byte alpha) => (byte)((channel * alpha + 127) / 255);

    /// <summary><paramref name="image"/> stretched to <paramref name="width"/> x <paramref name="height"/> pixels,
    /// nearest-neighbour: destination pixel d shows source pixel floor((d + 0.5)·S/D) on each axis, computed in
    /// integers. This is the sampling <see cref="ScreenSpace.InsetPixels"/> and <see cref="ScreenSpace.DrawnRegion"/>
    /// assume, made exact here instead of left to the renderer: Skia resolves an exact tie (a sample on a pixel
    /// boundary) by floating-point noise, differently at different display scales (see app-4-report.md). A window
    /// draws the result one source pixel per physical pixel. The same image when the size already matches.</summary>
    public static RgbaImage Scaled(RgbaImage image, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (width == image.Width && height == image.Height)
        {
            return image;
        }
        var columns = SourceIndices(image.Width, width);
        var rows = SourceIndices(image.Height, height);
        var source = image.Pixels;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var sourceRow = rows[y] * image.Width * 4;
            var row = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                Buffer.BlockCopy(source, sourceRow + columns[x] * 4, pixels, row + x * 4, 4);
            }
        }
        return new RgbaImage(width, height, pixels);
    }

    /// <summary>The source index each of <paramref name="destination"/> indices shows (pixel-centre sampling).</summary>
    internal static int[] SourceIndices(int source, int destination)
    {
        var indices = new int[destination];
        for (var d = 0; d < destination; d++)
        {
            indices[d] = (int)((2L * d + 1) * source / (2L * destination));
        }
        return indices;
    }
}

/// <summary>Every frame bitmap of one pet, both facings, built when the pet is shown and disposed when it is
/// unloaded; plus the frames stretched to a window's pixel size (<see cref="FrameBitmaps.Scaled"/>), made when first
/// shown at that size and kept.</summary>
public sealed class PetBitmaps : IDisposable
{
    /// <summary>Stretched bitmaps kept at most; past it the cache starts again (a size change of every action, many
    /// screen changes).</summary>
    private const int MaxScaled = 256;

    private readonly LoadedPet _pet;
    private readonly Dictionary<PetAction, (IReadOnlyList<Bitmap> Right, IReadOnlyList<Bitmap> Left)> _actions = [];
    private readonly Dictionary<(PetAction Action, int Index, bool Left, PixelSize Size), Bitmap> _scaled = [];
    private bool _disposed;

    public PetBitmaps(LoadedPet pet)
    {
        ArgumentNullException.ThrowIfNull(pet);
        _pet = pet;
        try
        {
            foreach (var (action, loaded) in pet.Actions)
            {
                _actions[action] = FrameBitmaps.For(loaded);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The bitmap for frame <paramref name="index"/> of <paramref name="action"/>; null for an action the
    /// pet does not have, an index out of range, or after <see cref="Dispose"/>.</summary>
    public Bitmap? Get(PetAction action, int index, bool facingLeft)
    {
        if (_disposed || !_actions.TryGetValue(action, out var both))
        {
            return null;
        }
        var list = facingLeft ? both.Left : both.Right;
        return index >= 0 && index < list.Count ? list[index] : null;
    }

    /// <summary>Frame <paramref name="index"/> of <paramref name="action"/> stretched to <paramref name="size"/>
    /// physical pixels, for drawing one bitmap pixel per window pixel; null when <see cref="Get(PetAction, int, bool)"/>
    /// would be null or the size is empty.</summary>
    public Bitmap? Get(PetAction action, int index, bool facingLeft, PixelSize size)
    {
        if (_disposed || size.Width < 1 || size.Height < 1 || !_pet.Actions.TryGetValue(action, out var loaded))
        {
            return null;
        }
        var frames = facingLeft ? loaded.Flipped : loaded.Frames;
        if (index < 0 || index >= frames.Count)
        {
            return null;
        }
        var image = frames[index];
        if (image.Width == size.Width && image.Height == size.Height)
        {
            return Get(action, index, facingLeft);
        }
        var key = (action, index, facingLeft, size);
        if (_scaled.TryGetValue(key, out var cached))
        {
            return cached;
        }
        if (_scaled.Count >= MaxScaled)
        {
            // The caller swaps the shown bitmap right after this call; Avalonia's renderer keeps its own reference to
            // a bitmap it is still drawing.
            DisposeScaled();
        }
        var bitmap = FrameBitmaps.ToBitmap(FrameBitmaps.Scaled(image, size.Width, size.Height));
        _scaled[key] = bitmap;
        return bitmap;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeScaled();
        foreach (var (right, left) in _actions.Values)
        {
            foreach (var bitmap in right.Concat(left))
            {
                bitmap.Dispose();
            }
        }
        _actions.Clear();
    }

    private void DisposeScaled()
    {
        foreach (var bitmap in _scaled.Values)
        {
            bitmap.Dispose();
        }
        _scaled.Clear();
    }
}
