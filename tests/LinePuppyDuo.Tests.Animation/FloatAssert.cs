using LinePuppyDuo.Core.Animation;
using Xunit;

namespace LinePuppyDuo.Tests.Animation;

/// <summary>
/// Approximate float comparison helpers.
/// </summary>
/// <remarks>
/// The animation engine is single precision (it mirrors the Kotlin
/// <c>Float</c> maths), so every numeric contract in these tests is locked with
/// an explicit tolerance instead of an exact bit comparison:
/// <see cref="Tolerance"/> is <c>1e-4f</c>.
/// </remarks>
internal static class FloatAssert
{
    /// <summary>The tolerance used for every approximate float assertion.</summary>
    public const float Tolerance = 1e-4f;

    /// <summary>Asserts <paramref name="actual"/> is within <see cref="Tolerance"/> of <paramref name="expected"/>.</summary>
    public static void Near(float expected, float actual, string? because = null)
    {
        Assert.True(
            MathF.Abs(expected - actual) <= Tolerance,
            because is null
                ? $"Expected {expected} (+/- {Tolerance}) but got {actual}."
                : $"Expected {expected} (+/- {Tolerance}) but got {actual}: {because}.");
    }

    /// <summary>Asserts <paramref name="actual"/> is within <see cref="Tolerance"/> of <paramref name="expected"/>.</summary>
    public static void Near(double expected, double actual, string? because = null)
    {
        Assert.True(
            Math.Abs(expected - actual) <= Tolerance,
            because is null
                ? $"Expected {expected} (+/- {Tolerance}) but got {actual}."
                : $"Expected {expected} (+/- {Tolerance}) but got {actual}: {because}.");
    }

    /// <summary>Asserts that a <see cref="Point2"/> matches the expected coordinates.</summary>
    public static void NearPoint(float expectedX, float expectedY, Point2 actual, string? because = null)
    {
        Near(expectedX, actual.X, because is null ? "X" : $"{because} (X)");
        Near(expectedY, actual.Y, because is null ? "Y" : $"{because} (Y)");
    }

    /// <summary>Asserts that every component of a <see cref="Transform2D"/> matches.</summary>
    public static void NearMatrix(Transform2D expected, Transform2D actual, string? because = null)
    {
        string prefix = because is null ? string.Empty : because + " ";
        Near(expected.A, actual.A, prefix + "A");
        Near(expected.B, actual.B, prefix + "B");
        Near(expected.C, actual.C, prefix + "C");
        Near(expected.D, actual.D, prefix + "D");
        Near(expected.Tx, actual.Tx, prefix + "Tx");
        Near(expected.Ty, actual.Ty, prefix + "Ty");
    }

    /// <summary>Asserts that a <see cref="Transform2D"/> matches six literal components.</summary>
    public static void NearMatrix(
        float a,
        float b,
        float c,
        float d,
        float tx,
        float ty,
        Transform2D actual,
        string? because = null)
    {
        NearMatrix(new Transform2D(a, b, c, d, tx, ty), actual, because);
    }
}
