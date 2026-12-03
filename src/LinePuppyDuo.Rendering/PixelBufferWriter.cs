using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// Copies a picture into a layered window's pixel buffer - without ever
/// writing past the end of that buffer.
/// </summary>
/// <remarks>
/// <para>
/// A layered window draws into a DIB that Win32 allocated for it. The picture
/// that goes in there comes from a Skia bitmap, and the two do not always have
/// the same size: the window is resized through the command queue, so for a
/// frame or two the window is still the old size while the bitmap is already
/// the new one.
/// </para>
/// <para>
/// A flat <c>Buffer.MemoryCopy</c> of "as many bytes as the bitmap holds"
/// therefore runs past the end of the DIB as soon as the bitmap is the bigger
/// of the two. That corrupts the GDI heap, and the CLR notices: the process
/// dies with <c>0xc0000005</c> and "internal error in the .NET Runtime"
/// (0x80131506) - a crash that looks completely unrelated to the picture that
/// was being drawn.
/// </para>
/// <para>
/// The copy below is therefore done row by row, and both the width and the
/// height are clamped to what the destination can actually hold.
/// </para>
/// </remarks>
public static class PixelBufferWriter
{
    /// <summary>
    /// Copies a Skia bitmap into the window's pixel buffer.
    /// </summary>
    /// <param name="bitmap">The source picture.</param>
    /// <param name="destination">The address of the DIB's pixel bits.</param>
    /// <param name="destinationStride">The row stride of the destination, in bytes.</param>
    /// <param name="destinationHeight">The number of rows the destination has.</param>
    public static unsafe void Copy(
        SKBitmap? bitmap,
        IntPtr destination,
        int destinationStride,
        int destinationHeight)
    {
        if (bitmap is null || destination == IntPtr.Zero || destinationStride <= 0 || destinationHeight <= 0)
        {
            return;
        }

        var pixels = bitmap.GetPixels();
        if (pixels == IntPtr.Zero)
        {
            return;
        }

        // Never copy more than the destination can hold: a row may not be
        // wider than the stride, and there may not be more rows than the
        // window has.
        var width = Math.Min(bitmap.Width, destinationStride / 4);
        var height = Math.Min(bitmap.Height, destinationHeight);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var rowBytes = width * 4;
        var source = (byte*)pixels;
        var target = (byte*)destination;
        var sourceStride = bitmap.RowBytes;

        for (var row = 0; row < height; row++)
        {
            Buffer.MemoryCopy(
                source + ((long)row * sourceStride),
                target + ((long)row * destinationStride),
                rowBytes,
                rowBytes);
        }
    }

    /// <summary>
    /// Clears the window's pixel buffer.
    /// </summary>
    /// <param name="destination">The address of the DIB's pixel bits.</param>
    /// <param name="destinationStride">The row stride of the destination, in bytes.</param>
    /// <param name="destinationHeight">The number of rows the destination has.</param>
    public static unsafe void Clear(IntPtr destination, int destinationStride, int destinationHeight)
    {
        if (destination == IntPtr.Zero || destinationStride <= 0 || destinationHeight <= 0)
        {
            return;
        }

        var total = (long)destinationStride * destinationHeight;
        if (total <= 0)
        {
            return;
        }

        if (total > int.MaxValue)
        {
            total = int.MaxValue;
        }

        new Span<byte>((void*)destination, (int)total).Clear();
    }
}
