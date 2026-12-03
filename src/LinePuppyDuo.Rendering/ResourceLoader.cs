using System.Reflection;

namespace LinePuppyDuo.Rendering;

/// <summary>
/// Loads the bundled artwork.
/// </summary>
/// <remarks>
/// The Android original reads the artwork from the APK's <c>assets/</c> folder.
/// On Windows the PNG files are embedded resources of this assembly, so a
/// stream is opened from the resource manifest instead.
/// </remarks>
public static class ResourceLoader
{
    private const string AssetPrefix = "LinePuppyDuo.Rendering.Assets.";

    /// <summary>
    /// Opens an embedded asset, or returns <c>null</c> when it is missing.
    /// </summary>
    /// <remarks>
    /// The returned stream is owned by the caller and must be disposed there.
    /// (An earlier revision disposed it here with <c>using</c>, which left the
    /// caller holding a closed stream - every artwork decode then failed and
    /// the pet rendered as a 1x1 transparent placeholder.)
    /// </remarks>
    public static Stream? OpenAsset(string name)
    {
        var assembly = typeof(ResourceLoader).Assembly;
        var resourceName = AssetPrefix + name;

        var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is not null)
        {
            return stream;
        }

        // Fall back to a suffix match: the default resource name embeds the
        // folder path with dots, but a renamed folder changes it.
        foreach (var candidate in assembly.GetManifestResourceNames())
        {
            if (candidate.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))
            {
                return assembly.GetManifestResourceStream(candidate);
            }
        }

        return null;
    }
}
