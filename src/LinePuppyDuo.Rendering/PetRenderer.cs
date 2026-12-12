using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// Rasterises a <see cref="PetFrame"/> with SkiaSharp.
/// </summary>
/// <remarks>
/// <para>This is the Windows counterpart of the Kotlin <c>LinePuppyView.onDraw</c>
/// method. The draw order is identical:</para>
/// <list type="number">
/// <item><description>map the 140x140 design space onto the window;</description></item>
/// <item><description>the soft ground shadow (not affected by the body transform);</description></item>
/// <item><description>the whole-body transform, then the artwork (and the bowl while eating);</description></item>
/// <item><description>the particles, back in plain design space.</description></item>
/// </list>
/// <para>All the animation maths lives in <c>LinePuppyDuo.Core.Animation</c>; this
/// class only turns numbers into pixels, so it holds no state that could drift
/// from the simulation.</para>
/// <para>The renderer owns two native particle paths, so it implements
/// <see cref="IDisposable"/> and its owner has to dispose it - otherwise every
/// pet that is shown leaks two paths.</para>
/// </remarks>
public sealed class PetRenderer : IDisposable
{
    private readonly ArtworkCache _artwork;

    /// <summary>
    /// The 3D sprite sheets, or <c>null</c> when the project was built
    /// without them.
    /// </summary>
    private readonly PuppySpriteSet? _sprites;

    /// <summary>
    /// Whether the 3D sheets are drawn instead of the flat cutout artwork.
    /// </summary>
    /// <remarks>
    /// Written by the UI thread and read by the render thread, so it is a
    /// volatile field: the pet has to switch the look while it is running.
    /// </remarks>
    private volatile bool _useSprites = true;

    /// <summary>
    /// The native particle shapes.
    /// </summary>
    /// <remarks>
    /// An <see cref="SKPath"/> owns native memory the GC cannot account for,
    /// so it has to be released explicitly - otherwise every renderer that is
    /// dropped without <see cref="Dispose"/> leaks two paths. The fields are
    /// nullable so a released renderer can never hand a dead path to Skia.
    /// </remarks>
    private SKPath? _heartPath;
    private SKPath? _starPath;
    private bool _disposed;

    public PetRenderer(ArtworkCache artwork, PuppySpriteSet? sprites = null)
    {
        _artwork = artwork ?? throw new ArgumentNullException(nameof(artwork));
        _sprites = sprites;
        _heartPath = BuildPath(ParticleGeometry.Heart);
        _starPath = BuildPath(ParticleGeometry.Star);
    }

    /// <summary>
    /// True when the 3D sprite sheets are drawn.
    /// </summary>
    /// <remarks>
    /// The sheets already carry the breathing and the state motion, so in this
    /// mode only the character switch "poof" is applied to the picture - the
    /// 2D breathing scale and the state transform would double the motion.
    /// The facing flip is skipped as well: the 3D puppy always looks at the
    /// viewer.
    /// </remarks>
    public bool UseSprites
    {
        get => _useSprites;
        set => _useSprites = value;
    }

    /// <summary>Draws one frame into <paramref name="canvas"/>.</summary>
    /// <param name="canvas">Target canvas, already sized to the window.</param>
    /// <param name="width">Width of the drawing surface, in pixels.</param>
    /// <param name="height">Height of the drawing surface, in pixels.</param>
    /// <param name="frame">The frame to draw.</param>
    /// <param name="dpiScale">Display density, so the artwork is decoded at the right resolution.</param>
    public void Draw(SKCanvas canvas, float width, float height, PetFrame frame, double dpiScale)
    {
        canvas.Clear(SKColors.Transparent);

        if (_disposed)
        {
            // The owner released the renderer; drawing the particle paths now
            // would touch native memory that is already gone.
            return;
        }

        var unit = Math.Min(width, height) / ArtworkLayout.DesignSize;

        canvas.Save();
        canvas.Translate(
            (width - (ArtworkLayout.DesignSize * unit)) / 2f,
            (height - (ArtworkLayout.DesignSize * unit)) / 2f);
        canvas.Scale(unit);

        DrawShadow(canvas, frame);

        canvas.Save();
        if (_useSprites && _sprites is not null)
        {
            ApplyBodyTransform(canvas, frame.PoofTransform);
            DrawSprite(canvas, frame, unit * dpiScale);
        }
        else
        {
            ApplyBodyTransform(canvas, frame.Body);
            DrawArtwork(canvas, frame, unit * dpiScale);
        }
        canvas.Restore();

        DrawParticles(canvas, frame);

        canvas.Restore();
    }

    private static void DrawShadow(SKCanvas canvas, PetFrame frame)
    {
        var alpha = frame.State == PuppyState.Dragged
            ? ArtworkLayout.ShadowAlphaDragged
            : ArtworkLayout.ShadowAlphaNormal;

        var rect = ArtworkLayout.ShadowRect;
        using var paint = new SKPaint
        {
            Color = new SKColor(0x00, 0x00, 0x00, (byte)alpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawOval(
            new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
            paint);
    }

    private static void ApplyBodyTransform(SKCanvas canvas, Transform2D transform)
    {
        // Transform2D is a 2x3 affine matrix laid out exactly like SKMatrix:
        //   | A C Tx |
        //   | B D Ty |
        var matrix = new SKMatrix
        {
            ScaleX = transform.A,
            SkewX = transform.C,
            TransX = transform.Tx,
            SkewY = transform.B,
            ScaleY = transform.D,
            TransY = transform.Ty,
            Persp0 = 0f,
            Persp1 = 0f,
            Persp2 = 1f,
        };

        canvas.Concat(ref matrix);
    }

    /// <summary>
    /// Draws one frame of the 3D sprite sheet.
    /// </summary>
    /// <param name="canvas">The target canvas.</param>
    /// <param name="frame">The frame description.</param>
    /// <param name="pixelsPerDesignUnit">Physical pixels per design unit.</param>
    private void DrawSprite(SKCanvas canvas, PetFrame frame, double pixelsPerDesignUnit)
    {
        if (_sprites is null)
        {
            return;
        }

        if (!_sprites.TryGetStrip(frame.Character, frame.State, out var strip) || strip is null)
        {
            // No sheet for this state - the flat artwork keeps the pet alive.
            DrawArtwork(canvas, frame, pixelsPerDesignUnit);
            return;
        }

        var index = strip.FrameIndexAt(frame.StateElapsedSeconds);

        // The sheet is scaled so that the character is as tall as the flat
        // artwork (114 design units) and its feet stay on the ground line.
        var rect = ArtworkLayout.PlaceSprite(
            PuppySpriteSet.FrameSize,
            PuppySpriteSet.CharacterHeightPx,
            PuppySpriteSet.GroundPx);
        var destination = new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.Medium,
        };
        canvas.DrawImage(strip.Image, strip.SourceRect(index), destination, paint);
    }

    private void DrawArtwork(SKCanvas canvas, PetFrame frame, double pixelsPerDesignUnit)
    {
        var targetHeightPx = Math.Max(1, (int)Math.Round(ArtworkLayout.TargetHeight * pixelsPerDesignUnit));
        var artwork = _artwork.Get(frame.Character, targetHeightPx);

        // The artwork is pre-scaled, so the destination rectangle keeps the
        // aspect ratio and lands exactly on the ground line.
        var bounds = ArtworkLayout.Place(artwork.Width, artwork.Height);

        using (var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.Medium,
        })
        using (var image = SKImage.FromBitmap(artwork))
        {
            canvas.DrawImage(
                image,
                new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
                paint);
        }

        if (frame.ShowBowl)
        {
            DrawBowl(canvas);
        }
    }

    private static void DrawBowl(SKCanvas canvas)
    {
        var bowl = ArtworkLayout.BowlRect;
        var food = ArtworkLayout.FoodRect;

        using (var fill = new SKPaint
        {
            Color = ToColor(ArtworkLayout.BowlFillColor, 255),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        })
        {
            canvas.DrawOval(new SKRect(bowl.Left, bowl.Top, bowl.Right, bowl.Bottom), fill);
        }

        using (var ink = new SKPaint
        {
            Color = ToColor(ArtworkLayout.BowlInkColor, 255),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = ArtworkLayout.BowlStrokeWidth,
        })
        {
            canvas.DrawOval(new SKRect(bowl.Left, bowl.Top, bowl.Right, bowl.Bottom), ink);
        }

        using (var foodPaint = new SKPaint
        {
            Color = ToColor(ArtworkLayout.FoodFillColor, 255),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        })
        {
            canvas.DrawOval(new SKRect(food.Left, food.Top, food.Right, food.Bottom), foodPaint);
        }
    }

    private void DrawParticles(SKCanvas canvas, PetFrame frame)
    {
        var particles = frame.Particles;
        if (particles.Count == 0)
        {
            return;
        }

        // The shapes belong to this renderer; after Dispose() there are none
        // left to draw.
        var heartPath = _heartPath;
        var starPath = _starPath;
        if (heartPath is null || starPath is null)
        {
            return;
        }

        for (var index = 0; index < particles.Count; index++)
        {
            var particle = particles[index];
            var alpha = ParticleGeometry.AlphaFor(particle.Type, particle.LifeRatio);
            if (alpha <= 0)
            {
                continue;
            }

            var color = ToColor(
                ParticleGeometry.ColorFor(particle.Type, frame.Character),
                alpha);

            switch (particle.Type)
            {
                case ParticleType.Heart:
                    DrawShape(canvas, heartPath, particle, color, 0f);
                    break;

                case ParticleType.Star:
                    // v1.5.0: the four-point stars spin as they fade, driven by
                    // the animation clock - not by their own spawn angle.
                    DrawShape(
                        canvas,
                        starPath,
                        particle,
                        color,
                        (float)(frame.TimeSeconds * ParticleGeometry.StarSpinDegreesPerSecond));
                    break;

                case ParticleType.Smoke:
                    // The smoke puffs expand as they fade: 1.0x at spawn up to
                    // 1.7x at the very end.
                    var smokeRadius =
                        particle.Size * (1.7f - (0.7f * particle.LifeRatio));
                    using (var paint = new SKPaint
                    {
                        Color = color,
                        IsAntialias = true,
                        Style = SKPaintStyle.Fill,
                    })
                    {
                        canvas.DrawCircle(particle.X, particle.Y, smokeRadius, paint);
                    }

                    break;

                case ParticleType.Note:
                    DrawTextParticle(canvas, ParticleGeometry.NoteText, particle, color);
                    break;

                case ParticleType.Zzz:
                    DrawTextParticle(canvas, ParticleGeometry.ZzzText, particle, color);
                    break;
            }
        }
    }

    private static void DrawShape(
        SKCanvas canvas,
        SKPath path,
        Particle particle,
        SKColor color,
        float extraRotationDegrees)
    {
        canvas.Save();
        canvas.Translate(particle.X, particle.Y);

        var rotation = particle.Angle + extraRotationDegrees;
        if (rotation != 0f)
        {
            canvas.RotateDegrees(rotation);
        }

        canvas.Scale(particle.Size, particle.Size);

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }

    /// <summary>
    /// The bold face the little text particles (notes, Zzz, hearts) use.
    /// </summary>
    /// <remarks>
    /// Built once and kept: a typeface is a native object, and creating one
    /// per particle per frame meant dozens of native allocations per second
    /// for a decoration nobody looks at closely.
    /// </remarks>
    private static readonly SKTypeface ParticleTypeface =
        SKTypeface.FromFamilyName(
            "Segoe UI",
            SKFontStyleWeight.Bold,
            SKFontStyleWidth.Normal,
            SKFontStyleSlant.Upright) ?? SKTypeface.Default;

    private static void DrawTextParticle(SKCanvas canvas, string text, Particle particle, SKColor color)
    {
        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            TextSize = ParticleGeometry.TextSizeFor(particle.Type, particle),
            Typeface = ParticleTypeface,
            TextAlign = SKTextAlign.Center,
        };

        canvas.DrawText(text, particle.X, particle.Y + ParticleGeometry.TextBaselineOffsetFor(particle.Type, particle), paint);
    }

    private static SKPath BuildPath(IReadOnlyList<PathSegment> segments)
    {
        var path = new SKPath();
        foreach (var segment in segments)
        {
            switch (segment.Kind)
            {
                case PathSegmentKind.MoveTo:
                    path.MoveTo(segment.X1, segment.Y1);
                    break;

                case PathSegmentKind.CubicTo:
                    path.CubicTo(segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3);
                    break;

                case PathSegmentKind.QuadTo:
                    path.QuadTo(segment.X1, segment.Y1, segment.X2, segment.Y2);
                    break;

                case PathSegmentKind.Close:
                    path.Close();
                    break;
            }
        }

        return path;
    }

    /// <summary>
    /// Converts a packed <c>0xAARRGGBB</c> colour plus a separate alpha into an
    /// <see cref="SKColor"/>.
    /// </summary>
    private static SKColor ToColor(uint argb, int alpha)
    {
        var r = (byte)((argb >> 16) & 0xFF);
        var g = (byte)((argb >> 8) & 0xFF);
        var b = (byte)(argb & 0xFF);

        // The Kotlin code multiplies the colour's own alpha by the life ratio
        // for smoke; keep the source alpha when it is already below full.
        var sourceAlpha = (byte)((argb >> 24) & 0xFF);
        var effective = (byte)Math.Clamp(alpha * sourceAlpha / 255, 0, 255);

        return new SKColor(r, g, b, effective);
    }

    /// <summary>
    /// Releases the native particle paths.
    /// </summary>
    /// <remarks>
    /// The two <see cref="SKPath"/> objects are the only native resources this
    /// class owns. Leaving them to the finalizer would keep their memory
    /// alive until the next GC - and the GC has no idea how big they are, so
    /// it may well never collect them in time. The owner (the desktop pet)
    /// therefore calls this when the overlay is torn down.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _heartPath?.Dispose();
        _heartPath = null;
        _starPath?.Dispose();
        _starPath = null;
    }
}
