using System.Text.Json;
using LinePuppyDuo.Core.Animation;
using LinePuppyDuo.Core.Model;
using SkiaSharp;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// One animation of one character, rendered in Unreal and stored as a
/// horizontal strip of frames.
/// </summary>
/// <remarks>
/// The strips are produced by <c>Unreal/Tools/rig</c>: the rigged puppies are
/// posed with the 13 state animations, every frame is captured against a
/// blue and a black backdrop and the pair is matted into a transparent PNG.
/// </remarks>
public sealed class SpriteStrip : IDisposable
{
    private readonly SKBitmap _bitmap;

    internal SpriteStrip(SKBitmap bitmap, int frameCount, double loopSeconds)
    {
        _bitmap = bitmap;
        Image = SKImage.FromBitmap(bitmap);
        FrameCount = Math.Max(1, frameCount);
        LoopSeconds = loopSeconds > 0 ? loopSeconds : 1.0;
    }

    /// <summary>The decoded strip.</summary>
    public SKImage Image { get; }

    /// <summary>How many frames the strip holds.</summary>
    public int FrameCount { get; }

    /// <summary>How long one loop of the animation takes, in seconds.</summary>
    public double LoopSeconds { get; }

    /// <summary>
    /// Picks the frame that belongs to a point in time.
    /// </summary>
    /// <param name="stateSeconds">
    /// How long the current state has been playing, in seconds.
    /// </param>
    /// <returns>The frame index; the animation loops seamlessly.</returns>
    public int FrameIndexAt(double stateSeconds) =>
        FrameIndexFor(stateSeconds, FrameCount, LoopSeconds);

    /// <summary>
    /// The frame index of a point in time inside a looping animation.
    /// </summary>
    /// <param name="stateSeconds">How long the state has been playing.</param>
    /// <param name="frameCount">How many frames the loop holds.</param>
    /// <param name="loopSeconds">How long one loop takes.</param>
    public static int FrameIndexFor(double stateSeconds, int frameCount, double loopSeconds)
    {
        if (frameCount <= 1)
        {
            return 0;
        }

        double loop = loopSeconds > 0 ? loopSeconds : 1.0;
        double t = stateSeconds % loop;
        if (t < 0)
        {
            t += loop;
        }

        // the epsilon keeps a frame boundary from falling to the frame
        // before it because of the rounding of the clock
        int index = (int)(t / loop * frameCount + 1e-6);
        return index >= frameCount ? frameCount - 1 : index;
    }

    /// <summary>The source rectangle of one frame inside the strip.</summary>
    /// <param name="index">The frame index.</param>
    public SKRectI SourceRect(int index) =>
        new(
            index * PuppySpriteSet.FrameSize,
            0,
            (index + 1) * PuppySpriteSet.FrameSize,
            PuppySpriteSet.FrameSize);

    /// <inheritdoc />
    public void Dispose()
    {
        Image.Dispose();
        _bitmap.Dispose();
    }
}

/// <summary>
/// The 3D sprite sheets of both characters - the "real" 3D puppy instead of
/// the flat cutout artwork.
/// </summary>
/// <remarks>
/// The sheets are embedded resources of this assembly (see
/// <c>LinePuppyDuo.Rendering.csproj</c>); the manifest
/// <c>3d/sprites.json</c> lists which strip belongs to which state.
/// <para>
/// A sheet is a few megabytes, so only the states that are actually played
/// are kept in memory - the cache holds a handful of them and drops the least
/// recently used one.
/// </para>
/// <para>
/// When the assets are missing (an old build, a broken install) the loader
/// returns <c>null</c> and the renderer falls back to the flat artwork.
/// </para>
/// </remarks>
public sealed class PuppySpriteSet : IDisposable
{
    /// <summary>Edge length of one frame, in pixels.</summary>
    public const int FrameSize = ArtworkLayout.SpriteFrameSize;

    /// <summary>Height of the character inside a frame, in pixels.</summary>
    public const int CharacterHeightPx = ArtworkLayout.SpriteCharacterHeightPx;

    /// <summary>Distance between the character's feet and the frame's bottom, in pixels.</summary>
    public const int GroundPx = ArtworkLayout.SpriteGroundPx;

    /// <summary>How many sheets are kept decoded at the same time.</summary>
    private const int MaxCachedStrips = 4;

    private sealed class StripInfo
    {
        public string File { get; init; } = string.Empty;

        public int Frames { get; init; }

        public double Loop { get; init; }
    }

    private readonly Dictionary<(PuppyCharacter Character, PuppyState State), StripInfo> _infos = new();

    private readonly Dictionary<(PuppyCharacter Character, PuppyState State), SpriteStrip> _cache = new();

    private readonly LinkedList<(PuppyCharacter Character, PuppyState State)> _usage = new();

    private readonly object _gate = new();

    private PuppySpriteSet()
    {
    }

    /// <summary>
    /// Reads the manifest, or returns <c>null</c> when it is not available.
    /// </summary>
    /// <remarks>
    /// The sheets themselves are decoded on demand, so a missing sheet only
    /// costs that one state.
    /// </remarks>
    public static PuppySpriteSet? TryLoad()
    {
        try
        {
            using var manifestStream = ResourceLoader.OpenAsset("3d.sprites.json");
            if (manifestStream is null)
            {
                return null;
            }

            using var document = JsonDocument.Parse(manifestStream);
            var root = document.RootElement;

            var set = new PuppySpriteSet();
            var characters = root.GetProperty("characters");
            foreach (var character in characters.EnumerateObject())
            {
                if (!TryParseCharacter(character.Name, out var parsed))
                {
                    continue;
                }

                var states = character.Value.GetProperty("states");
                foreach (var state in states.EnumerateObject())
                {
                    if (!Enum.TryParse(state.Name, ignoreCase: true, out PuppyState parsedState))
                    {
                        continue;
                    }

                    var info = state.Value;
                    set._infos[(parsed, parsedState)] = new StripInfo
                    {
                        File = info.GetProperty("file").GetString() ?? string.Empty,
                        Frames = info.GetProperty("frames").GetInt32(),
                        Loop = info.GetProperty("loop").GetDouble(),
                    };
                }
            }

            return set._infos.Count == 0 ? null : set;
        }
        catch (Exception)
        {
            // A broken sprite package must never take the pet down.
            return null;
        }
    }

    private static bool TryParseCharacter(string name, out PuppyCharacter character)
    {
        switch (name)
        {
            case nameof(PuppyCharacter.Maltese):
                character = PuppyCharacter.Maltese;
                return true;
            case nameof(PuppyCharacter.GoldenRetriever):
                character = PuppyCharacter.GoldenRetriever;
                return true;
            default:
                character = PuppyCharacter.Maltese;
                return false;
        }
    }

    /// <summary>
    /// Looks up the strip of one state, decoding it when it is not cached.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="state">The animation.</param>
    /// <param name="strip">The strip, or <c>null</c>.</param>
    public bool TryGetStrip(PuppyCharacter character, PuppyState state, out SpriteStrip? strip)
    {
        strip = null;
        if (!_infos.TryGetValue((character, state), out var info))
        {
            return false;
        }

        lock (_gate)
        {
            var key = (character, state);
            if (_cache.TryGetValue(key, out var cached))
            {
                Touch(key);
                strip = cached;
                return true;
            }
        }

        var loaded = Load(info);
        if (loaded is null)
        {
            return false;
        }

        lock (_gate)
        {
            var key = (character, state);
            if (_cache.TryGetValue(key, out var raced))
            {
                // Another thread decoded the same sheet; keep the cached one.
                loaded.Dispose();
                Touch(key);
                strip = raced;
                return true;
            }

            _cache[key] = loaded;
            Touch(key);
            EvictOverflow();
        }

        strip = loaded;
        return true;
    }

    private static SpriteStrip? Load(StripInfo info)
    {
        if (string.IsNullOrEmpty(info.File))
        {
            return null;
        }

        try
        {
            using var stream = ResourceLoader.OpenAsset("3d." + info.File);
            if (stream is null)
            {
                return null;
            }

            using var data = new MemoryStream();
            stream.CopyTo(data);
            data.Position = 0;
            var bitmap = SKBitmap.Decode(data);
            return bitmap is null ? null : new SpriteStrip(bitmap, info.Frames, info.Loop);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Touch((PuppyCharacter Character, PuppyState State) key)
    {
        _usage.Remove(key);
        _usage.AddFirst(key);
    }

    private void EvictOverflow()
    {
        while (_cache.Count > MaxCachedStrips && _usage.Last is { } oldest)
        {
            _usage.RemoveLast();
            if (_cache.Remove(oldest.Value, out var evicted))
            {
                evicted.Dispose();
            }
        }
    }

    /// <summary>True when the manifest lists at least one state.</summary>
    public bool HasSprites => _infos.Count > 0;

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var strip in _cache.Values)
        {
            strip.Dispose();
        }

        _cache.Clear();
        _usage.Clear();
    }
}
