namespace LinePuppyDuo.Core.Interaction;

/// <summary>
/// Pure window geometry, kept out of the overlay host so it can be unit-tested.
/// </summary>
/// <remarks>
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/overlay/OverlayGeometry.kt</c>.
/// </remarks>
public static class OverlayGeometry
{
    /// <summary>
    /// Snap a pet window's left edge to the nearest horizontal screen side.
    /// Returns <paramref name="windowX"/> unchanged if the screen is too narrow
    /// to hold the pet.
    /// </summary>
    /// <param name="windowX">Current left edge of the pet window, in pixels.</param>
    /// <param name="petWidth">Width of the pet window, in pixels.</param>
    /// <param name="screenWidth">Width of the screen, in pixels.</param>
    /// <returns>The snapped left edge, in pixels.</returns>
    public static int SnapXToNearestEdge(int windowX, int petWidth, int screenWidth)
    {
        if (petWidth >= screenWidth)
        {
            return 0;
        }

        var maxX = screenWidth - petWidth;
        var petCenter = windowX + petWidth / 2;

        // Integer division on purpose: the pet snaps right when its centre sits
        // exactly on the middle of the screen, which is what the Kotlin original
        // does with `petCenter < screenWidth / 2`.
        return petCenter < screenWidth / 2 ? 0 : maxX;
    }

    /// <summary>Clamp an arbitrary drag position into the visible screen work area.</summary>
    /// <param name="windowX">Requested left edge of the pet window, in pixels.</param>
    /// <param name="petWidth">Width of the pet window, in pixels.</param>
    /// <param name="screenWidth">Width of the screen, in pixels.</param>
    /// <returns>The clamped left edge, in pixels.</returns>
    public static int ClampXToScreen(int windowX, int petWidth, int screenWidth)
    {
        // Kotlin's `coerceIn(0, max)` throws when min > max; here the upper
        // bound is `max(screenWidth - petWidth, 0)` and the lower bound is 0,
        // so min <= max always holds and `Math.Clamp` is exactly equivalent.
        var upper = Math.Max(screenWidth - petWidth, 0);
        return Math.Clamp(windowX, 0, upper);
    }
}
