using System.Text.Json;

using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// The categories of the bundled phrase library.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/repository/PhraseRepository.kt</c>.
/// </remarks>
public enum PhraseCategory
{
    /// <summary>The pet was switched in.</summary>
    SwitchIn,

    /// <summary>The pet was patted on the head.</summary>
    HeadPat,

    /// <summary>The phone battery is low.</summary>
    LowBattery,

    /// <summary>The user did not move for a long time.</summary>
    SedentaryReminder,

    /// <summary>The pet greets the user.</summary>
    Greeting,
}

/// <summary>
/// The key of a <see cref="PhraseCategory"/> inside the phrase library.
/// </summary>
public static class PhraseCategoryExtensions
{
    /// <summary>
    /// The key of the category, e.g. <c>sedentary_reminder</c>.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The key.</returns>
    public static string Key(this PhraseCategory category) => category switch
    {
        PhraseCategory.SwitchIn => "switch_in",
        PhraseCategory.HeadPat => "head_pat",
        PhraseCategory.LowBattery => "low_battery",
        PhraseCategory.SedentaryReminder => "sedentary_reminder",
        PhraseCategory.Greeting => "greeting",
        _ => "greeting",
    };
}

/// <summary>
/// Answers with a random phrase of the bundled phrase library.
///
/// The Android original reads the asset from the APK and keeps a small code
/// fallback so that taps keep working even if the asset is unreadable. The
/// port does not touch the file system: the platform layer loads the embedded
/// resource and hands the parsed phrases over, the code fallback stays here.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/repository/PhraseRepository.kt</c>.
/// </remarks>
public sealed class PhraseRepository
{
    /// <summary>
    /// The phrase of last resort, used when neither the asset nor the code
    /// fallback knows the category.
    /// </summary>
    public const string FallbackPhrase = "汪呜…";

    private static readonly PhraseCategory[] Categories =
    {
        PhraseCategory.SwitchIn,
        PhraseCategory.HeadPat,
        PhraseCategory.LowBattery,
        PhraseCategory.SedentaryReminder,
        PhraseCategory.Greeting,
    };

    /// <summary>
    /// The code fallback of the Kotlin original: a small phrase library that
    /// keeps the taps alive even if the asset is unreadable.
    /// </summary>
    private static readonly Dictionary<string, string[]> Fallback = new(StringComparer.Ordinal)
    {
        [BuildKey(PuppyCharacter.Maltese, PhraseCategory.SwitchIn)] = new[]
        {
            "汪呜！本小狗登场♡",
            "哼哼~ 换我来陪你啦！",
        },
        [BuildKey(PuppyCharacter.Maltese, PhraseCategory.HeadPat)] = new[]
        {
            "呜哇…再摸一下嘛！",
            "本小狗才没有很享受呢…♡",
        },
        [BuildKey(PuppyCharacter.Maltese, PhraseCategory.LowBattery)] = new[]
        {
            "汪呜…我快没电啦，主人记得充电！",
        },
        [BuildKey(PuppyCharacter.Maltese, PhraseCategory.SedentaryReminder)] = new[]
        {
            "主人坐太久啦，起来喝口水嘛~",
        },
        [BuildKey(PuppyCharacter.Maltese, PhraseCategory.Greeting)] = new[]
        {
            "汪呜！今天也要和主人黏在一起♡",
        },
        [BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.SwitchIn)] = new[]
        {
            "汪~ 小金毛来啦，主人贴贴！",
        },
        [BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.HeadPat)] = new[]
        {
            "嘿嘿…主人的手好舒服~",
            "汪~ 再摸一会儿嘛。",
        },
        [BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.LowBattery)] = new[]
        {
            "呜…电量快见底了，主人记得充电哦。",
        },
        [BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.SedentaryReminder)] = new[]
        {
            "主人，坐太久啦，起来走两步吧~",
        },
        [BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.Greeting)] = new[]
        {
            "汪~ 今天也一起慢慢过吧。",
        },
    };

    private readonly IReadOnlyDictionary<string, string[]> _phrases;
    private readonly Random _random;

    /// <summary>
    /// Creates the repository.
    /// </summary>
    /// <param name="phrases">
    /// The phrases of the embedded resource, keyed by
    /// <see cref="BuildKey"/>. May be <see langword="null"/> when the
    /// resource could not be read.
    /// </param>
    /// <param name="random">The source of randomness.</param>
    public PhraseRepository(
        IReadOnlyDictionary<string, string[]>? phrases = null,
        Random? random = null)
    {
        _phrases = phrases ?? new Dictionary<string, string[]>(StringComparer.Ordinal);
        _random = random ?? Random.Shared;
    }

    /// <summary>
    /// The key of a phrase: the persisted character name, a colon and the
    /// category key, e.g. <c>MALTESE:head_pat</c>.
    /// </summary>
    /// <param name="character">The pet.</param>
    /// <param name="category">The category.</param>
    /// <returns>The key.</returns>
    public static string BuildKey(PuppyCharacter character, PhraseCategory category) =>
        PuppyCharacterInfo.ToStored(character) + ":" + category.Key();

    /// <summary>
    /// Picks a random phrase of a category.
    /// </summary>
    /// <param name="character">The pet that speaks the phrase.</param>
    /// <param name="category">The category.</param>
    /// <returns>The phrase.</returns>
    public string RandomPhrase(PuppyCharacter character, PhraseCategory category)
    {
        var key = BuildKey(character, category);
        var pool = ResolvePool(key);
        return pool[_random.Next(pool.Length)];
    }

    /// <summary>
    /// The three step fallback: the embedded resource, then the code fallback,
    /// then the phrase of last resort.
    /// </summary>
    private string[] ResolvePool(string key)
    {
        if (_phrases.TryGetValue(key, out var fromAsset) && fromAsset.Length > 0)
        {
            return fromAsset;
        }

        if (Fallback.TryGetValue(key, out var fromCode))
        {
            return fromCode;
        }

        return new[] { FallbackPhrase };
    }

    /// <summary>
    /// Parses the phrase library of the embedded resource.
    ///
    /// The Kotlin original parses the asset inside the repository; the port
    /// keeps the parsing logic here but leaves the file access to the platform
    /// layer.
    /// </summary>
    /// <param name="text">The JSON of the phrase library.</param>
    /// <returns>The phrases, keyed by <see cref="BuildKey"/>.</returns>
    public static IReadOnlyDictionary<string, string[]> ParseAssetJson(string text)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return result;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            foreach (var character in new[] { PuppyCharacter.Maltese, PuppyCharacter.GoldenRetriever })
            {
                if (!root.TryGetProperty(PuppyCharacterInfo.ToStored(character), out var role) ||
                    role.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var category in Categories)
                {
                    if (!role.TryGetProperty(category.Key(), out var array) ||
                        array.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var phrases = new List<string>();
                    foreach (var item in array.EnumerateArray())
                    {
                        var phrase = OptString(item).Trim();
                        if (phrase.Length > 0)
                        {
                            phrases.Add(phrase);
                        }
                    }

                    if (phrases.Count > 0)
                    {
                        result[BuildKey(character, category)] = phrases.ToArray();
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The Kotlin counterpart is <c>JSONArray.optString(index)</c>.
    /// </summary>
    private static string OptString(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Null => "null",
        JsonValueKind.Undefined => string.Empty,
        _ => element.GetRawText(),
    };
}
