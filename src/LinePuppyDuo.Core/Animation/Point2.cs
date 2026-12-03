namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// A point in the pet's 140x140 design space (the same units the Kotlin
/// <c>LinePuppyView</c> uses: 1 unit == 1/140 of the view's short side).
/// </summary>
public readonly struct Point2 : IEquatable<Point2>
{
    /// <summary>Horizontal coordinate, in design units.</summary>
    public readonly float X;

    /// <summary>Vertical coordinate, in design units.</summary>
    public readonly float Y;

    /// <summary>Creates a point.</summary>
    /// <param name="x">Horizontal coordinate, in design units.</param>
    /// <param name="y">Vertical coordinate, in design units.</param>
    public Point2(float x, float y)
    {
        X = x;
        Y = y;
    }

    /// <summary>The origin (0, 0).</summary>
    public static Point2 Zero => new(0f, 0f);

    /// <inheritdoc />
    public bool Equals(Point2 other) => X.Equals(other.X) && Y.Equals(other.Y);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Point2 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(X, Y);

    /// <inheritdoc />
    public override string ToString() => $"({X}, {Y})";

    /// <summary>Component-wise addition.</summary>
    public static Point2 operator +(Point2 left, Point2 right) =>
        new(left.X + right.X, left.Y + right.Y);

    /// <summary>Component-wise subtraction.</summary>
    public static Point2 operator -(Point2 left, Point2 right) =>
        new(left.X - right.X, left.Y - right.Y);

    /// <summary>Uniform scaling.</summary>
    public static Point2 operator *(Point2 value, float factor) =>
        new(value.X * factor, value.Y * factor);

    /// <summary>Equality.</summary>
    public static bool operator ==(Point2 left, Point2 right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(Point2 left, Point2 right) => !left.Equals(right);
}
