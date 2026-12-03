using SkiaSharp;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// The 140 x 140 design space the pet is authored in.
/// </summary>
/// <remarks>
/// The Android original uses the same numbers
/// (<c>DESIGN_SIZE = 140f</c>, <c>GROUND_Y = 126f</c>,
/// <c>TARGET_HEIGHT = 114f</c> in <c>PuppyBitmapRenderer</c>), so both ports
/// place the artwork identically.
/// </remarks>
public static class DesignSpace
{
    /// <summary>Edge length of the square design space.</summary>
    public const float Size = 140f;

    /// <summary>Y coordinate of the ground line the paws stand on.</summary>
    public const float GroundY = 126f;

    /// <summary>Height the character artwork is scaled to.</summary>
    public const float TargetHeight = 114f;

    /// <summary>Y coordinate of the top of the artwork (GroundY - TargetHeight).</summary>
    public const float SpriteTop = GroundY - TargetHeight;

    /// <summary>Horizontal centre of the design space.</summary>
    public const float CenterX = Size / 2f;

    /// <summary>
    /// Computes the destination rectangle of the artwork inside the design
    /// space: scaled to <see cref="TargetHeight"/>, bottom edge on
    /// <see cref="GroundY"/>, horizontally centred.
    /// </summary>
    /// <param name="sourceWidth">Width of the source artwork in pixels.</param>
    /// <param name="sourceHeight">Height of the source artwork in pixels.</param>
    public static SKRect ArtworkBounds(float sourceWidth, float sourceHeight)
    {
        if (sourceWidth <= 0f || sourceHeight <= 0f)
        {
            return SKRect.Empty;
        }

        var scale = TargetHeight / sourceHeight;
        var width = sourceWidth * scale;
        var left = CenterX - (width / 2f);
        return new SKRect(left, SpriteTop, left + width, GroundY);
    }
}

/// <summary>
/// The character artwork, decoded once and pre-scaled for the current display
/// density.
/// </summary>
/// <remarks>
/// Ported from
/// <c>app/src/main/java/com/linepuppy/app/ui/overlay/PuppyArtworkCache.kt</c>.
/// The Android version keeps an 8 MB <c>LruCache</c> keyed by
/// "character@targetPx"; there are only two characters, so a dictionary with
/// the same key is enough.
/// </remarks>
public sealed class ArtworkCache : IDisposable
{
    private const string MalteseAsset = "puppy_maltese.png";
    private const string RetrieverAsset = "puppy_retriever.png";

    private readonly Dictionary<string, SKBitmap> _cache = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    /// <summary>Maps a character to the resource name of its artwork.</summary>
    public static string AssetNameFor(PuppyCharacter character) => character switch
    {
        PuppyCharacter.GoldenRetriever => RetrieverAsset,
        _ => MalteseAsset,
    };

    /// <summary>
    /// Returns the artwork scaled to <paramref name="targetHeightPx"/>. The
    /// result is cached; the caller must not dispose it.
    /// </summary>
    /// <remarks>
    /// The decode happens outside the lock - it is slow, and holding the lock
    /// would stall every frame that only wants to read the cached bitmap. The
    /// loser of a decode race disposes its own bitmap below, because only one
    /// of the two can stay in the cache.
    /// </remarks>
    public SKBitmap Get(PuppyCharacter character, int targetHeightPx)
    {
        var key = CacheKey(character, targetHeightPx);

        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached) && !cached.IsNull)
            {
                return cached;
            }
        }

        var bitmap = Load(character, targetHeightPx);

        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var raced) && !raced.IsNull)
            {
                // Another thread decoded the same artwork while we were busy.
                // Its bitmap stays in the cache, so ours has to go - otherwise
                // the loser's native pixels would leak.
                bitmap.Dispose();
                return raced;
            }

            // Any previous entry is already released (that is why we got
            // here), so it is dropped instead of being disposed a second time.
            _cache.Remove(key);
            _cache[key] = bitmap;
        }

        return bitmap;
    }

    /// <summary>
    /// Hands the artwork to the caller and takes it out of the cache.
    /// </summary>
    /// <remarks>
    /// The returned bitmap belongs to the caller, which has to dispose it; the
    /// cache never touches it again. This is how a short-lived cache hands its
    /// artwork over without leaking the native pixels. It must only be used on
    /// a cache nobody else reads from - a shared cache would hand out a
    /// bitmap that is released under the other reader's feet.
    /// </remarks>
    /// <param name="character">The character whose artwork is wanted.</param>
    /// <param name="targetHeightPx">Height of the wanted artwork, in pixels.</param>
    /// <returns>The artwork; the caller owns it.</returns>
    public SKBitmap Take(PuppyCharacter character, int targetHeightPx)
    {
        var key = CacheKey(character, targetHeightPx);

        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached) && !cached.IsNull)
            {
                // The ownership moves to the caller, so the entry is removed:
                // the cache must not dispose the bitmap a second time.
                _cache.Remove(key);
                return cached;
            }
        }

        // Nothing cached: decode a fresh bitmap that only the caller owns.
        return Load(character, targetHeightPx);
    }

    /// <summary>True when the artwork for this character/size is already decoded.</summary>
    public bool IsCached(PuppyCharacter character, int targetHeightPx)
    {
        var key = CacheKey(character, targetHeightPx);
        lock (_lock)
        {
            return _cache.ContainsKey(key);
        }
    }

    private static string CacheKey(PuppyCharacter character, int targetHeightPx) =>
        $"{AssetNameFor(character)}@{targetHeightPx}";

    /// <summary>
    /// Decodes the artwork and pre-scales it. A failure yields a 1x1 fully
    /// transparent bitmap instead of an exception - the Android original does
    /// the same so a broken asset never crashes the overlay.
    /// </summary>
    private static SKBitmap Load(PuppyCharacter character, int targetHeightPx)
    {
        SKBitmap? source = null;
        try
        {
            using var stream = ResourceLoader.OpenAsset(AssetNameFor(character));
            if (stream is null)
            {
                return TransparentPlaceholder();
            }

            source = SKBitmap.Decode(stream);
            if (source is null)
            {
                return TransparentPlaceholder();
            }

            var height = Math.Max(1, targetHeightPx);
            var width = Math.Max(1, (int)Math.Round(source.Width * (double)height / source.Height));

            var target = new SKBitmap(
                new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var canvas = new SKCanvas(target))
            using (var image = SKImage.FromBitmap(source))
            using (var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.Medium,
            })
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawImage(image, new SKRect(0, 0, width, height), paint);
            }

            return target;
        }
        catch (Exception)
        {
            return TransparentPlaceholder();
        }
        finally
        {
            source?.Dispose();
        }
    }

    private static SKBitmap TransparentPlaceholder() =>
        new(new SKImageInfo(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul));

    /// <summary>Releases every cached bitmap.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            foreach (var bitmap in _cache.Values)
            {
                bitmap.Dispose();
            }

            _cache.Clear();
        }
    }

    /// <summary>Releases every cached bitmap.</summary>
    /// <remarks>
    /// The cache owns native bitmaps the GC cannot account for, so it has to
    /// be disposed explicitly - the finalizer would only release them at the
    /// next collection, which may never come in time.
    /// </remarks>
    public void Dispose()
    {
        Clear();
        GC.SuppressFinalize(this);
    }
}
