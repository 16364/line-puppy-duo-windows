using LinePuppyDuo.Rendering;
using SkiaSharp;
using Xunit;

namespace LinePuppyDuo.Tests.Rendering;

/// <summary>
/// The contract of <see cref="PixelBufferWriter"/>: copying a picture into a
/// layered window's DIB must never write past the end of that DIB.
/// </summary>
/// <remarks>
/// This is the guard against the crash that killed the pet: the window's
/// buffer and the Skia bitmap do not always have the same size (the window is
/// resized through the command queue), and a copy that ignored that wrote past
/// the end of the GDI heap. The CLR then died with an internal error
/// (0x80131506) instead of a normal exception.
/// </remarks>
public sealed class PixelBufferWriterTest
{
    [Fact]
    public void Copy_WritesEveryPixelOfAMatchingBuffer()
    {
        const int size = 8;
        using var bitmap = CreateBitmap(size, size, SKColors.Red);
        var destination = new byte[size * size * 4];

        unsafe
        {
            fixed (byte* target = destination)
            {
                PixelBufferWriter.Copy(bitmap, (IntPtr)target, size * 4, size);
            }
        }

        // Every pixel of a solid, opaque bitmap has to be there.
        for (var index = 0; index < destination.Length; index += 4)
        {
            Assert.Equal(0xFF, destination[index + 3]);
        }
    }

    [Fact]
    public void Copy_ClampsToTheDestinationHeight()
    {
        // A 64 row bitmap into a buffer that only has 4 rows: only the first
        // four rows may be written.
        const int bitmapHeight = 64;
        const int destinationHeight = 4;
        const int stride = 16;

        using var bitmap = CreateBitmap(4, bitmapHeight, SKColors.Blue);
        var destination = new byte[(stride * destinationHeight) + 64];

        unsafe
        {
            fixed (byte* target = destination)
            {
                PixelBufferWriter.Copy(bitmap, (IntPtr)target, stride, destinationHeight);
            }
        }

        // The guard bytes behind the buffer must still be untouched.
        for (var index = stride * destinationHeight; index < destination.Length; index++)
        {
            Assert.Equal(0, destination[index]);
        }
    }

    [Fact]
    public void Copy_ClampsToTheDestinationStride()
    {
        // A 64 pixel wide bitmap into a buffer whose stride only holds 4
        // pixels: the copy must not spill into the next row.
        const int stride = 16;
        const int rows = 4;

        using var bitmap = CreateBitmap(64, rows, SKColors.Green);
        var destination = new byte[stride * rows];

        unsafe
        {
            fixed (byte* target = destination)
            {
                PixelBufferWriter.Copy(bitmap, (IntPtr)target, stride, rows);
            }
        }

        // Every row keeps its own four pixels; the rest of the row is padding.
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.Equal(0xFF, destination[(row * stride) + (column * 4) + 3]);
            }

            for (var column = 4; column < (stride / 4); column++)
            {
                Assert.Equal(0, destination[(row * stride) + (column * 4)]);
            }
        }
    }

    [Fact]
    public void Copy_IgnoresANullDestination()
    {
        using var bitmap = CreateBitmap(4, 4, SKColors.White);

        PixelBufferWriter.Copy(bitmap, IntPtr.Zero, 16, 4);
    }

    [Fact]
    public void Copy_IgnoresANullBitmap()
    {
        var destination = new byte[64];

        unsafe
        {
            fixed (byte* target = destination)
            {
                PixelBufferWriter.Copy(null, (IntPtr)target, 16, 4);
            }
        }

        Assert.All(destination, value => Assert.Equal(0, value));
    }

    [Fact]
    public void Clear_OnlyTouchesTheBuffer()
    {
        const int stride = 16;
        const int rows = 4;
        var destination = new byte[(stride * rows) + 32];
        Array.Fill(destination, (byte)0xAB);

        unsafe
        {
            fixed (byte* target = destination)
            {
                PixelBufferWriter.Clear((IntPtr)target, stride, rows);
            }
        }

        Assert.All(destination[..(stride * rows)], value => Assert.Equal(0, value));
        Assert.All(destination[(stride * rows)..], value => Assert.Equal(0xAB, value));
    }

    private static SKBitmap CreateBitmap(int width, int height, SKColor color)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(color);
        }

        return bitmap;
    }
}
