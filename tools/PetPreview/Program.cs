using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.Preview;

/// <summary>
/// Renders the pet offline - once with the flat artwork and once with the
/// 3D sprite sheets - so the rendering path can be checked without putting
/// the overlay on the screen.
/// </summary>
/// <remarks>
/// Usage: <c>PetPreview.exe [output folder]</c> writes
/// <c>pet_2d.png</c> and <c>pet_3d.png</c> (a grid of the 13 states) plus a
/// short report on the console.
/// </remarks>
internal static class Program
{
    private const int Cell = 200;
    private const int Columns = 5;

    private static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);

        using var artwork = new ArtworkCache();
        using var sprites = PuppySpriteSet.TryLoad();
        Console.WriteLine($"[preview] sprite set: {(sprites is null ? "MISSING" : "loaded")}");

        var states = Enum.GetValues<PuppyState>();
        var rows = (states.Length + Columns - 1) / Columns;

        foreach (var useSprites in new[] { false, true })
        {
            using var sheet = new SKBitmap(new SKImageInfo(Columns * Cell, rows * Cell, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(sheet))
            {
                canvas.Clear(new SKColor(0x1E, 0x1E, 0x24));

                for (var i = 0; i < states.Length; i++)
                {
                    var frame = BuildFrame(states[i]);
                    var cell = new SKRect(
                        (i % Columns) * Cell,
                        (i / Columns) * Cell,
                        ((i % Columns) + 1) * Cell,
                        ((i / Columns) + 1) * Cell);

                    using var bitmap = new SKBitmap(new SKImageInfo(Cell, Cell, SKColorType.Bgra8888, SKAlphaType.Premul));
                    using (var cellCanvas = new SKCanvas(bitmap))
                    {
                        cellCanvas.Clear(SKColors.Transparent);
                        using var renderer = new PetRenderer(artwork, sprites) { UseSprites = useSprites };
                        try
                        {
                            renderer.Draw(cellCanvas, Cell, Cell, frame, 1.0);
                        }
                        catch (Exception exception)
                        {
                            Console.WriteLine($"[preview] {states[i]} failed: {exception}");
                        }
                    }

                    if (useSprites)
                    {
                        var frames = 0;
                        SpriteStrip? strip = null;
                        var found = sprites is not null &&
                                    sprites.TryGetStrip(PuppyCharacter.Maltese, states[i], out strip);
                        if (strip is not null)
                        {
                            frames = strip.FrameCount;
                        }

                        var painted = 0;
                        for (var y = 0; y < Cell; y++)
                        {
                            for (var x = 0; x < Cell; x++)
                            {
                                if (bitmap.GetPixel(x, y).Alpha > 8)
                                {
                                    painted++;
                                }
                            }
                        }

                        Console.WriteLine(
                            $"[preview] {states[i]}: strip={(found ? frames.ToString() : "none")} " +
                            $"painted={painted} elapsed={frame.StateElapsedSeconds:F3}s");
                    }

                    using var image = SKImage.FromBitmap(bitmap);
                    canvas.DrawImage(image, new SKRect(0, 0, Cell, Cell), cell);
                }
            }

            var path = Path.Combine(outDir, useSprites ? "pet_3d.png" : "pet_2d.png");
            using (var data = sheet.Encode(SKEncodedImageFormat.Png, 100))
            using (var stream = File.Create(path))
            {
                data.SaveTo(stream);
            }

            Console.WriteLine($"[preview] {(useSprites ? "3D" : "2D")} sheet -> {path}");
        }

        return 0;
    }

    private static PetFrame BuildFrame(PuppyState state)
    {
        var animator = new PetAnimator(PuppyCharacter.Maltese);
        animator.PlayState(state);

        // a bit into the animation, so the frame is not the very first pose
        for (var i = 0; i < 20; i++)
        {
            animator.Tick(16);
        }

        return animator.BuildFrame();
    }
}
