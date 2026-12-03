namespace LinePuppyDuo.Core.Animation;

/// <summary>
/// A 2x3 affine matrix with Skia's <c>SKMatrix</c> semantics:
/// <code>
/// | A  C  Tx |
/// | B  D  Ty |
/// | 0  0  1  |
/// </code>
/// The six components map onto Skia as <c>scaleX=A</c>, <c>skewX=C</c>,
/// <c>transX=Tx</c>, <c>skewY=B</c>, <c>scaleY=D</c>, <c>transY=Ty</c>.
///
/// <para><b>Composition order.</b> This mirrors the Android <c>Canvas</c> /
/// Skia call order used by the Kotlin original: <b>the most recently added
/// operation is the outermost one</b> (it is left-multiplied onto the
/// accumulated matrix). Consequently
/// <c>a.Concat(b).Apply(p) == b.Apply(a.Apply(p))</c>, which is exactly what
/// a sequence of <c>canvas.scale()</c> / <c>canvas.rotate()</c> /
/// <c>canvas.translate()</c> calls in that order produces.</para>
///
/// <para>The Kotlin source keeps every transform in single precision
/// (<c>Float</c>); this port does the same so the two implementations agree
/// bit-for-bit on the same inputs.</para>
/// </summary>
public readonly struct Transform2D : IEquatable<Transform2D>
{
    /// <summary>Row 0, column 0 (Skia <c>scaleX</c>).</summary>
    public readonly float A;

    /// <summary>Row 1, column 0 (Skia <c>skewY</c>).</summary>
    public readonly float B;

    /// <summary>Row 0, column 1 (Skia <c>skewX</c>).</summary>
    public readonly float C;

    /// <summary>Row 1, column 1 (Skia <c>scaleY</c>).</summary>
    public readonly float D;

    /// <summary>Horizontal translation (Skia <c>transX</c>).</summary>
    public readonly float Tx;

    /// <summary>Vertical translation (Skia <c>transY</c>).</summary>
    public readonly float Ty;

    /// <summary>Creates a matrix from its six components.</summary>
    /// <param name="a">Row 0, column 0.</param>
    /// <param name="b">Row 1, column 0.</param>
    /// <param name="c">Row 0, column 1.</param>
    /// <param name="d">Row 1, column 1.</param>
    /// <param name="tx">Horizontal translation.</param>
    /// <param name="ty">Vertical translation.</param>
    public Transform2D(float a, float b, float c, float d, float tx, float ty)
    {
        A = a;
        B = b;
        C = c;
        D = d;
        Tx = tx;
        Ty = ty;
    }

    /// <summary>The identity matrix - leaves every point unchanged.</summary>
    public static Transform2D Identity { get; } = new(1f, 0f, 0f, 1f, 0f, 0f);

    /// <summary>True when the matrix is (numerically) the identity.</summary>
    public bool IsIdentity =>
        A == 1f && B == 0f && C == 0f && D == 1f && Tx == 0f && Ty == 0f;

    /// <summary>
    /// Appends a translation to this transform.
    /// </summary>
    /// <param name="dx">Horizontal offset, in design units.</param>
    /// <param name="dy">Vertical offset, in design units.</param>
    /// <returns>
    /// A transform that first applies <c>this</c> and then translates by
    /// (<paramref name="dx"/>, <paramref name="dy"/>).
    /// </returns>
    public Transform2D Translate(float dx, float dy) =>
        Concat(new Transform2D(1f, 0f, 0f, 1f, dx, dy));

    /// <summary>
    /// Appends a scale around a pivot point.
    /// </summary>
    /// <param name="sx">Horizontal scale factor.</param>
    /// <param name="sy">Vertical scale factor.</param>
    /// <param name="pivotX">Pivot x, in design units.</param>
    /// <param name="pivotY">Pivot y, in design units.</param>
    /// <returns>
    /// A transform that first applies <c>this</c> and then scales around the
    /// pivot, exactly like <c>canvas.scale(sx, sy, pivotX, pivotY)</c>.
    /// </returns>
    public Transform2D Scale(float sx, float sy, float pivotX, float pivotY) =>
        Concat(new Transform2D(
            sx,
            0f,
            0f,
            sy,
            pivotX - sx * pivotX,
            pivotY - sy * pivotY));

    /// <summary>
    /// Appends a rotation around a pivot point.
    /// </summary>
    /// <param name="degrees">Rotation angle in degrees, clockwise on screen.</param>
    /// <param name="pivotX">Pivot x, in design units.</param>
    /// <param name="pivotY">Pivot y, in design units.</param>
    /// <returns>
    /// A transform that first applies <c>this</c> and then rotates around the
    /// pivot, exactly like <c>canvas.rotate(degrees, pivotX, pivotY)</c>.
    /// </returns>
    public Transform2D Rotate(float degrees, float pivotX, float pivotY)
    {
        // Kotlin/Skia both evaluate the angle in single precision:
        // radians = degrees * PI / 180 with a float PI.
        float radians = degrees * MathF.PI / 180f;
        float cos = MathF.Cos(radians);
        float sin = MathF.Sin(radians);
        return Concat(new Transform2D(
            cos,
            sin,
            -sin,
            cos,
            pivotX - cos * pivotX + sin * pivotY,
            pivotY - sin * pivotX - cos * pivotY));
    }

    /// <summary>
    /// Composes this transform with <paramref name="other"/>.
    /// </summary>
    /// <param name="other">
    /// The transform applied afterwards, expressed in the local coordinate
    /// system produced by <c>this</c>.
    /// </param>
    /// <returns>
    /// The composition <c>other * this</c>, i.e.
    /// <c>result.Apply(p) == other.Apply(this.Apply(p))</c>.
    /// </returns>
    public Transform2D Concat(Transform2D other) => new(
        other.A * A + other.C * B,
        other.B * A + other.D * B,
        other.A * C + other.C * D,
        other.B * C + other.D * D,
        other.A * Tx + other.C * Ty + other.Tx,
        other.B * Tx + other.D * Ty + other.Ty);

    /// <summary>Transforms a point.</summary>
    /// <param name="x">Source x.</param>
    /// <param name="y">Source y.</param>
    /// <returns>The transformed point.</returns>
    public Point2 Apply(float x, float y) =>
        new(A * x + C * y + Tx, B * x + D * y + Ty);

    /// <summary>Transforms a point.</summary>
    /// <param name="point">The source point.</param>
    /// <returns>The transformed point.</returns>
    public Point2 Apply(Point2 point) => Apply(point.X, point.Y);

    /// <inheritdoc />
    public bool Equals(Transform2D other) =>
        A.Equals(other.A) &&
        B.Equals(other.B) &&
        C.Equals(other.C) &&
        D.Equals(other.D) &&
        Tx.Equals(other.Tx) &&
        Ty.Equals(other.Ty);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Transform2D other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(A, B, C, D, Tx, Ty);

    /// <inheritdoc />
    public override string ToString() =>
        $"[{A} {C} {Tx}; {B} {D} {Ty}]";
}
