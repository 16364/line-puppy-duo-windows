namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// A hand-written port of Android's <c>OvershootInterpolator</c> with the
/// default tension of 2.
///
/// The Kotlin original used the framework class directly; this port
/// re-implements the exact same formula so the animation engine stays free
/// of any platform dependency.
///
/// Formula (Android source):
/// <code>
/// if (input == 1f) return 1f;
/// t = input - 1f;
/// t2 = t * t;
/// tTension = t * tension;
/// return t2 * ((tension + 1f) * t + tension) + 1f;
/// </code>
/// </summary>
public static class OvershootInterpolator
{
    /// <summary>The tension the Kotlin original used (Android's default).</summary>
    public const float Tension = 2f;

    /// <summary>
    /// Evaluates the interpolation.
    /// </summary>
    /// <param name="input">Progress, normally in <c>[0, 1]</c>.</param>
    /// <returns>
    /// The eased value. It overshoots above 1 (peak of about 1.1317 at
    /// input = 5/9) before settling back on 1.
    /// </returns>
    public static float Interpolate(float input)
    {
        if (input == 1f)
        {
            return 1f;
        }

        float t = input - 1f;
        float t2 = t * t;
        return t2 * ((Tension + 1f) * t + Tension) + 1f;
    }
}
