using System.Drawing;
using System.Drawing.Imaging;
using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// Builds a multi-resolution Windows icon from the pet artwork.
/// </summary>
/// <remarks>
/// The Android project ships adaptive launcher icons as PNGs in several
/// densities. Windows wants a single multi-size <c>.ico</c>, so the artwork is
/// rendered once per size and packed into one file.
/// </remarks>
public static class IconBuilder
{
    /// <summary>The icon sizes Windows asks for.</summary>
    public static IReadOnlyList<int> DefaultSizes { get; } = new[] { 16, 24, 32, 48, 64, 128, 256 };

    /// <summary>
    /// Renders the character into a bitmap of the requested size.
    /// </summary>
    /// <param name="artwork">The decoded character artwork.</param>
    /// <param name="size">The edge length of the square icon.</param>
    public static SKBitmap RenderIcon(SKBitmap artwork, int size)
    {
        var target = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);

        // The artwork is a full body; an icon wants the head only. Crop the
        // top third of the sprite and fit it into the square.
        var cropTop = artwork.Height * 0.06f;
        var cropHeight = artwork.Height * 0.52f;
        var source = new SKRect(0, cropTop, artwork.Width, cropTop + cropHeight);

        var side = size * 0.88f;
        var inset = (size - side) / 2f;
        var destination = new SKRect(inset, inset, inset + side, inset + side);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.Medium,
        };
        using var image = SKImage.FromBitmap(artwork);
        canvas.DrawImage(image, destination, source, paint);

        return target;
    }

    /// <summary>
    /// Packs the rendered sizes into a single <c>.ico</c> file.
    /// </summary>
    /// <param name="artwork">The decoded character artwork.</param>
    /// <param name="path">Where to write the icon.</param>
    /// <param name="sizes">The sizes to include.</param>
    public static void WriteIcon(SKBitmap artwork, string path, IReadOnlyList<int>? sizes = null)
    {
        var wanted = sizes ?? DefaultSizes;
        var rendered = new List<(int Size, byte[] Png)>(wanted.Count);

        foreach (var size in wanted)
        {
            using var bitmap = RenderIcon(artwork, size);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            if (data is null)
            {
                throw new InvalidOperationException($"The PNG encoding of the {size} px icon failed.");
            }

            rendered.Add((size, data.ToArray()));
        }

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        WriteIco(stream, rendered);
    }

    /// <summary>
    /// Writes an ICO container holding PNG-compressed images.
    /// </summary>
    private static void WriteIco(Stream stream, IReadOnlyList<(int Size, byte[] Png)> images)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);

        // ICONDIR
        writer.Write((ushort)0);              // reserved
        writer.Write((ushort)1);              // type: icon
        writer.Write((ushort)images.Count);

        // ICONDIRENTRY - the size is stored as a byte, so 256 becomes 0.
        // Every entry is 16 bytes wide, and it has to point at the image data
        // that follows the header. The offsets are therefore computed first.
        var headerSize = 6 + (16 * images.Count);
        var offsets = new int[images.Count];
        var cursor = headerSize;
        for (var index = 0; index < images.Count; index++)
        {
            offsets[index] = cursor;
            cursor += images[index].Png.Length;
        }

        for (var index = 0; index < images.Count; index++)
        {
            var (size, png) = images[index];
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);             // palette size
            writer.Write((byte)0);             // reserved
            writer.Write((ushort)1);           // colour planes
            writer.Write((ushort)32);          // bits per pixel
            writer.Write(png.Length);
            writer.Write(offsets[index]);      // offset of the image data
        }

        foreach (var (_, png) in images)
        {
            writer.Write(png);
        }
    }
}
