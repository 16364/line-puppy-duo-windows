namespace LinePuppyDuo.Core.Model;

/// <summary>
/// The two original characters. Persisted by enum name, never by ordinal:
/// reordering this enum must not silently change a returning user's pet.
///
/// The Kotlin original references Android string resources; here the texts are
/// inlined so that <c>LinePuppyDuo.Core</c> stays free of any platform
/// dependency and can be unit tested on any OS.
///
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/model/PuppyCharacter.kt</c>.
/// </summary>
public enum PuppyCharacter
{
    /// <summary>马尔济斯 · the pure-white one holding the yellow flower.</summary>
    Maltese,

    /// <summary>小金毛 · the cream-beige one holding the pink hearts.</summary>
    GoldenRetriever,
}

/// <summary>
/// Presentation data for a <see cref="PuppyCharacter"/>. Kept out of the enum
/// itself so the enum stays a plain, ordinal-stable identifier.
/// </summary>
public static class PuppyCharacterInfo
{
    public static string Label(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "马尔济斯",
        PuppyCharacter.GoldenRetriever => "小金毛",
        _ => "马尔济斯",
    };

    public static string Tagline(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "纯白 · 举黄花的小可爱",
        PuppyCharacter.GoldenRetriever => "奶油色 · 举双心的温柔暖男",
        _ => "纯白 · 举黄花的小可爱",
    };

    /// <summary>One line that tells the user what kind of companion this is.</summary>
    public static string Persona(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "率真活泼的小傲娇，最爱比心和粘着主人",
        PuppyCharacter.GoldenRetriever => "温顺敦厚的大暖男，天然呆但包容力满分",
        _ => "率真活泼的小傲娇，最爱比心和粘着主人",
    };

    /// <summary>Personality keywords shown as chips on the character card.</summary>
    public static IReadOnlyList<string> Traits(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => new[] { "活泼", "傲娇", "爱撒娇" },
        PuppyCharacter.GoldenRetriever => new[] { "温柔", "天然呆", "暖男" },
        _ => new[] { "活泼", "傲娇", "爱撒娇" },
    };

    /// <summary>The character's signature move, which is also its marketing hook.</summary>
    public static string Signature(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "招牌动作 · 双手抱起珊瑚红大爱心",
        PuppyCharacter.GoldenRetriever => "招牌动作 · 单手举起粉玫瑰",
        _ => "招牌动作 · 双手抱起珊瑚红大爱心",
    };

    /// <summary>What the character likes to do.</summary>
    public static string Like(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "喜欢和主人贴贴，偶尔也会提一提好朋友小金毛",
        PuppyCharacter.GoldenRetriever => "喜欢默默陪在主人身边，主人累的时候给你暖心蹭蹭",
        _ => "喜欢和主人贴贴，偶尔也会提一提好朋友小金毛",
    };

    /// <summary>How the character sounds when it talks.</summary>
    public static string Voice(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "语气俏皮爱撒娇，常说「汪呜！」「哼哼~」「比心！」",
        PuppyCharacter.GoldenRetriever => "语气温暖真诚，常说「汪~」「嘿嘿」「贴贴~」",
        _ => "语气俏皮爱撒娇，常说「汪呜！」「哼哼~」「比心！」",
    };

    /// <summary>Body colour, as 0xAARRGGBB.</summary>
    public static uint BodyColor(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => 0xFFFFFFFF,
        PuppyCharacter.GoldenRetriever => 0xFFE8C89A,
        _ => 0xFFFFFFFF,
    };

    /// <summary>Signature prop colour, as 0xAARRGGBB.</summary>
    public static uint SignatureColor(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => 0xFFF2D65C,
        PuppyCharacter.GoldenRetriever => 0xFFF4A9AE,
        _ => 0xFFF2D65C,
    };

    /// <summary>Whole-body scale, applied on top of the design-space transform.</summary>
    public static float VisualScale(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => 1.0f,
        PuppyCharacter.GoldenRetriever => 1.06f,
        _ => 1.0f,
    };

    /// <summary>The other character - used by the "switch partner" menu entry.</summary>
    public static PuppyCharacter Other(PuppyCharacter character) =>
        character == PuppyCharacter.Maltese ? PuppyCharacter.GoldenRetriever : PuppyCharacter.Maltese;

    /// <summary>
    /// Resolves a persisted value. The Kotlin original persists the enum
    /// <c>name</c> ("MALTESE" / "GOLDEN_RETRIEVER"); both spellings are
    /// accepted so a settings file written by either port loads.
    /// </summary>
    public static PuppyCharacter FromStored(string? value) => value switch
    {
        "MALTESE" or "Maltese" => PuppyCharacter.Maltese,
        "GOLDEN_RETRIEVER" or "GoldenRetriever" => PuppyCharacter.GoldenRetriever,
        _ => PuppyCharacter.Maltese,
    };

    /// <summary>The persisted spelling, matching the Android app's format.</summary>
    public static string ToStored(PuppyCharacter character) => character switch
    {
        PuppyCharacter.Maltese => "MALTESE",
        PuppyCharacter.GoldenRetriever => "GOLDEN_RETRIEVER",
        _ => "MALTESE",
    };
}
