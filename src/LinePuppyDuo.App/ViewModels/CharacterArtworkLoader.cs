using System.IO;
using System.Windows.Media.Imaging;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Rendering;
using SkiaSharp;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// Decodes the two character portraits for the control panel.
/// </summary>
/// <remarks>
/// The overlay embeds <c>puppy_maltese.png</c> / <c>puppy_retriever.png</c> in
/// <c>LinePuppyDuo.Rendering</c>; those very same assets are reused as the
/// card portraits so the panel never shows a placeholder icon. A decode
/// failure yields <c>null</c> and the cards fall back to their emoji badge.
/// <para>The decoded bitmap is owned by this loader and released again as
/// soon as it has been encoded - a temporary cache that is simply dropped
/// would leak the native pixels, because the GC does not know how much
/// memory they take.</para>
/// </remarks>
public static class CharacterArtworkLoader
{
    /// <summary>Height of the decoded portrait in device pixels.</summary>
    private const int PortraitHeight = 220;

    /// <summary>
    /// Decodes both portraits.
    /// </summary>
    /// <returns>The decoded artwork; the portraits are <c>null</c> when decoding failed.</returns>
    public static CharacterArtwork Load() => new(
        Load(PuppyCharacter.Maltese),
        Load(PuppyCharacter.GoldenRetriever));

    /// <summary>
    /// Decodes one portrait and freezes it, so it can be created on a
    /// background thread and bound from the UI thread.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns>The frozen bitmap, or <c>null</c>.</returns>
    public static BitmapImage? Load(PuppyCharacter character)
    {
        // The cache lives only for this call, and `Take` moves the ownership
        // of the decoded bitmap to this method: the cache no longer frees it,
        // so the native pixels are released exactly once - by us, in the
        // finally block below. The caller only ever gets the WPF image, which
        // is built from the encoded PNG bytes and therefore never refers to
        // the released Skia bitmap.
        using var cache = new ArtworkCache();
        SKBitmap? owned = null;

        try
        {
            owned = cache.Take(character, PortraitHeight);
            if (owned.IsNull || owned.Width <= 1 || owned.Height <= 1)
            {
                return null;
            }

            using var data = owned.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            if (data is null)
            {
                return null;
            }

            using var stream = new MemoryStream(data.ToArray());
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            // A broken asset must never stop the panel from opening.
            return null;
        }
        finally
        {
            // We own the bitmap, so we release it. The cache would not touch
            // it any more - `Take` took it out of the cache - so this is the
            // only dispose and the native pixels are not freed twice.
            owned?.Dispose();
        }
    }
}
