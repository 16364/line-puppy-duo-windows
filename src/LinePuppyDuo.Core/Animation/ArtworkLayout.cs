namespace LinePuppyDuo.Core.Animation;

/// <summary>An axis-aligned rectangle in the 140x140 design space.</summary>
public readonly struct DesignRect
{
    /// <summary>Left edge, in design units.</summary>
    public readonly float Left;

    /// <summary>Top edge, in design units.</summary>
    public readonly float Top;

    /// <summary>Right edge, in design units.</summary>
    public readonly float Right;

    /// <summary>Bottom edge, in design units.</summary>
    public readonly float Bottom;

    /// <summary>Creates a rectangle.</summary>
    /// <param name="left">Left edge.</param>
    /// <param name="top">Top edge.</param>
    /// <param name="right">Right edge.</param>
    /// <param name="bottom">Bottom edge.</param>
    public DesignRect(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    /// <summary>Rectangle width, in design units.</summary>
    public float Width => Right - Left;

    /// <summary>Rectangle height, in design units.</summary>
    public float Height => Bottom - Top;

    /// <inheritdoc />
    public override string ToString() => $"[{Left}, {Top}, {Right}, {Bottom}]";
}

/// <summary>
/// The layout maths of the artwork, ported 1:1 from
/// <c>PuppyBitmapRenderer.kt</c>.
///
/// The Kotlin renderer scales the original reference PNG proportionally so
/// that it is 114 design units tall, its bottom edge sits on the ground line
/// (y = 126) and it is horizontally centred in the 140 unit design space.
/// The top edge therefore lands at y = 12, which leaves the top ~34 units
/// free for raised props, Zzz, notes and hearts so the window manager never
/// clips them.
/// </summary>
public static class ArtworkLayout
{
    /// <summary>The size of the design space (Kotlin <c>DESIGN_SIZE</c>).</summary>
    public const float DesignSize = 140f;

    /// <summary>The ground line the pet stands on (Kotlin <c>GROUND_Y</c>).</summary>
    public const float GroundY = 126f;

    /// <summary>
    /// The height the artwork is scaled to (Kotlin <c>TARGET_HEIGHT</c>).
    /// </summary>
    public const float TargetHeight = 114f;

    /// <summary>The bowl drawn next to the pet while it eats.</summary>
    public static DesignRect BowlRect { get; } = new(54f, 113f, 86f, 124f);

    /// <summary>The food inside the bowl.</summary>
    public static DesignRect FoodRect { get; } = new(59f, 111f, 81f, 117f);

    /// <summary>The soft shadow ellipse under the pet.</summary>
    public static DesignRect ShadowRect { get; } = new(40f, GroundY - 2.5f, 100f, GroundY + 4f);

    /// <summary>The shadow alpha used while the pet is dragged.</summary>
    public const int ShadowAlphaDragged = 26;

    /// <summary>The shadow alpha used in every other state.</summary>
    public const int ShadowAlphaNormal = 34;

    /// <summary>Edge length of one 3D sprite frame, in pixels.</summary>
    /// <remarks>
    /// The 3D sheets are rendered in Unreal (see <c>Unreal/Tools/rig</c>):
    /// every frame is 192 x 192 pixels and the character inside it is 144
    /// pixels tall, with 8 pixels of room below its feet.
    /// </remarks>
    public const int SpriteFrameSize = 192;

    /// <summary>Height of the character inside a 3D sprite frame, in pixels.</summary>
    public const int SpriteCharacterHeightPx = 144;

    /// <summary>
    /// Distance between the character's feet and the bottom edge of a 3D
    /// sprite frame, in pixels.
    /// </summary>
    public const int SpriteGroundPx = 8;

    /// <summary>
    /// The rectangle a 3D sprite frame is drawn into.
    /// </summary>
    /// <remarks>
    /// The character is scaled so that it is as tall as the flat artwork
    /// (114 design units) and its feet stay on the ground line.
    /// </remarks>
    /// <param name="frameSize">The edge length of the frame, in pixels.</param>
    /// <param name="characterHeightPx">The height of the character, in pixels.</param>
    /// <param name="groundPx">The room below the feet, in pixels.</param>
    public static DesignRect PlaceSprite(int frameSize, int characterHeightPx, int groundPx)
    {
        float unitsPerPixel = TargetHeight / characterHeightPx;
        float width = frameSize * unitsPerPixel;
        float height = frameSize * unitsPerPixel;
        float left = (DesignSize / 2f) - (width / 2f);
        float top = GroundY + (groundPx * unitsPerPixel) - height;
        return new DesignRect(left, top, left + width, top + height);
    }

    /// <summary>The bowl fill colour (Kotlin <c>0xFFF3EFE4</c>).</summary>
    public const uint BowlFillColor = 0xFFF3EFE4;

    /// <summary>The bowl outline colour (Kotlin <c>0xFF2B2B2B</c>).</summary>
    public const uint BowlInkColor = 0xFF2B2B2B;

    /// <summary>The food colour (Kotlin <c>0xFFD9A441</c>).</summary>
    public const uint FoodFillColor = 0xFFD9A441;

    /// <summary>The bowl outline stroke width (Kotlin <c>2.4f</c>).</summary>
    public const float BowlStrokeWidth = 2.4f;

    /// <summary>
    /// Computes the target rectangle of the artwork inside the design space.
    /// </summary>
    /// <remarks>
    /// Ported verbatim from <c>PuppyBitmapRenderer.place()</c>:
    /// <code>
    /// val scale = TARGET_HEIGHT / bitmap.height.toFloat()
    /// val width = bitmap.width * scale
    /// val left = (DESIGN_SIZE - width) / 2f
    /// dst.set(left, GROUND_Y - TARGET_HEIGHT, left + width, GROUND_Y)
    /// </code>
    /// </remarks>
    /// <param name="bitmapWidth">The width of the source image, in pixels.</param>
    /// <param name="bitmapHeight">The height of the source image, in pixels.</param>
    /// <returns>The destination rectangle, in design units.</returns>
    public static DesignRect Place(int bitmapWidth, int bitmapHeight)
    {
        float scale = TargetHeight / bitmapHeight;
        float width = bitmapWidth * scale;
        float left = (DesignSize - width) / 2f;
        return new DesignRect(left, GroundY - TargetHeight, left + width, GroundY);
    }
}
