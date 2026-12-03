using System.Diagnostics;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Platform.Windows;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.Smoke;

/// <summary>
/// A headless-ish smoke test for the layered overlay window.
/// </summary>
/// <remarks>
/// It proves the risky part of the Windows port on its own: that a
/// <c>UpdateLayeredWindow</c> surface can be created, painted and positioned,
/// and that the pixels outside the sprite stay fully transparent so the mouse
/// can reach the application underneath.
///
/// Usage: <c>OverlaySmoke.exe [seconds]</c>
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        var seconds = args.Length > 0 && int.TryParse(args[0], out var parsed) ? parsed : 10;
        var size = 140;

        Console.WriteLine($"[smoke] creating overlay window ({size}x{size})");
        var artwork = new ArtworkCache();

        // Diagnose the embedded assets first - a missing PNG silently degrades
        // to a 1x1 transparent placeholder and the pet would be invisible.
        var renderingAssembly = typeof(ArtworkCache).Assembly;
        Console.WriteLine($"[smoke] embedded assets: {string.Join(", ", renderingAssembly.GetManifestResourceNames())}");
        using (var probe = ResourceLoader.OpenAsset("puppy_maltese.png"))
        {
            Console.WriteLine(probe is null
                ? "[smoke] !! puppy_maltese.png NOT FOUND"
                : $"[smoke] puppy_maltese.png found, {probe.Length} bytes");
        }

        var artworkProbe = artwork.Get(PuppyCharacter.Maltese, 114);
        Console.WriteLine($"[smoke] artwork decoded: {artworkProbe.Width}x{artworkProbe.Height}, {artworkProbe.ByteCount} bytes");

        using var window = new OverlayWindow("LinePuppyDuoSmoke", size, size);

        var frames = 0L;
        var lastFrame = Stopwatch.StartNew();

        try
        {
            window.Start((pixels, stride) =>
            {
                frames++;

                using var bitmap = new SKBitmap(
                    new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(bitmap))
                {
                    canvas.Clear(SKColors.Transparent);

                    var source = artwork.Get(PuppyCharacter.Maltese, 114);
                    var bounds = DesignSpace.ArtworkBounds(source.Width, source.Height);
                    using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Medium };
                    using var image = SKImage.FromBitmap(source);
                    canvas.DrawImage(image, bounds, paint);
                }

                unsafe
                {
                    var byteCount = bitmap.ByteCount;
                    var from = (byte*)bitmap.GetPixels();
                    var to = (byte*)pixels;
                    Buffer.MemoryCopy(from, to, byteCount, byteCount);
                }

                if (frames == 1)
                {
                    Console.WriteLine($"[smoke] first frame presented after {lastFrame.ElapsedMilliseconds} ms");

                    // Alpha statistics prove the sprite really is opaque in
                    // the middle and fully transparent in the corners (the
                    // corners are what lets the mouse through).
                    var opaque = 0;
                    var transparent = 0;
                    var test = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
                    using (var c = new SKCanvas(test))
                    {
                        c.Clear(SKColors.Transparent);
                        var src = artwork.Get(PuppyCharacter.Maltese, 114);
                        var b = DesignSpace.ArtworkBounds(src.Width, src.Height);
                        using var p = new SKPaint { IsAntialias = true };
                        using var img = SKImage.FromBitmap(src);
                        c.DrawImage(img, b, p);
                    }

                    for (var y = 0; y < size; y++)
                    {
                        for (var x = 0; x < size; x++)
                        {
                            if (test.GetPixel(x, y).Alpha > 8)
                            {
                                opaque++;
                            }
                            else
                            {
                                transparent++;
                            }
                        }
                    }

                    Console.WriteLine($"[smoke] alpha probe: {opaque} opaque px / {transparent} transparent px, corner alpha = {test.GetPixel(0, 0).Alpha}");
                }
            });
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[smoke] FAILED to start the overlay: {exception}");
            return 1;
        }

        window.MoveTo(60, 120);
        window.SetVisible(true);

        Console.WriteLine($"[smoke] window handle = 0x{window.Handle.ToInt64():X}");
        Console.WriteLine($"[smoke] running for {seconds}s ...");

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(500);
        }

        var fps = frames / Math.Max(0.001, lastFrame.Elapsed.TotalSeconds);
        Console.WriteLine($"[smoke] frames = {frames}, average {fps:F1} fps");
        Console.WriteLine("[smoke] done");
        return 0;
    }
}
