namespace LinePuppyDuo.Core.Model;

/// <summary>
/// Palette from the v1.3.1 hand-drawn sticker references: pure white Maltese,
/// cream-beige Retriever (#E8C89A), coral-pink collar, pink hearts, yellow
/// five-petal flower, red tongue.
///
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/model/PuppyPalette.kt</c>.
/// Values are 0xAARRGGBB.
/// </summary>
public static class PuppyPalette
{
    public const uint Outline = 0xFF1E1E1E;
    public const uint Maltese = 0xFFFFFFFF;
    public const uint MalteseShade = 0xFFF1F1F1;
    public const uint MalteseLight = 0xFFFFFFFF;
    public const uint Retriever = 0xFFE8C89A;
    public const uint RetrieverShade = 0xFFD9B57F;
    public const uint RetrieverLight = 0xFFF2DCB4;
    public const uint Collar = 0xFFE86E7A;
    public const uint Heart = 0xFFF4A9AE;
    public const uint HeartShade = 0xFFE78A92;
    public const uint Rose = 0xFFF4A9AE;      // alias kept for API compatibility
    public const uint RoseShade = 0xFFE78A92;
    public const uint Stem = 0xFF6FA85F;
    public const uint Leaf = 0xFF7DBE72;
    public const uint Tongue = 0xFFC84B4B;
    public const uint Flower = 0xFFF2D65C;
    public const uint FlowerCenter = 0xFFE0A93A;
}
