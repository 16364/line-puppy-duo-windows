using System.Reflection;

using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the three step fallback of <see cref="PhraseRepository"/>
/// (embedded asset -> built-in fallback -> "汪呜…"), the key format of the
/// phrase library and its JSON parser.
/// </summary>
public class PhraseRepositoryTest
{
    public static IEnumerable<object[]> CharacterAndCategoryPairs()
    {
        foreach (var character in Enum.GetValues<PuppyCharacter>())
        {
            foreach (var category in Enum.GetValues<PhraseCategory>())
            {
                yield return new object[] { character, category };
            }
        }
    }

    [Fact]
    public void asset_phrase_wins_over_the_built_in_fallback()
    {
        var asset = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [PhraseRepository.BuildKey(PuppyCharacter.Maltese, PhraseCategory.HeadPat)] =
                new[] { "来自词典的专属台词" },
        };

        var repository = new PhraseRepository(asset, new Random(7));

        Assert.Equal(
            "来自词典的专属台词",
            repository.RandomPhrase(PuppyCharacter.Maltese, PhraseCategory.HeadPat));
    }

    [Theory]
    [MemberData(nameof(CharacterAndCategoryPairs))]
    public void built_in_fallback_is_used_when_the_asset_is_missing(PuppyCharacter character, PhraseCategory category)
    {
        var repository = new PhraseRepository(null, new Random(1234));
        var phrase = repository.RandomPhrase(character, category);

        Assert.False(string.IsNullOrWhiteSpace(phrase));
        Assert.NotEqual(PhraseRepository.FallbackPhrase, phrase);
    }

    [Fact]
    public void an_empty_asset_pool_falls_back_to_the_built_in_library()
    {
        var asset = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [PhraseRepository.BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.Greeting)] = Array.Empty<string>(),
        };

        var repository = new PhraseRepository(asset, new Random(0));

        var phrase = repository.RandomPhrase(PuppyCharacter.GoldenRetriever, PhraseCategory.Greeting);
        Assert.Equal("汪~ 今天也一起慢慢过吧。", phrase);
    }

    [Theory]
    [MemberData(nameof(CharacterAndCategoryPairs))]
    public void built_in_fallback_library_covers_every_character_and_category(PuppyCharacter character, PhraseCategory category)
    {
        var repository = new PhraseRepository(null);

        // Every supported pair is known to the code fallback, so the phrase of
        // last resort is not what a user sees for a valid pair.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Assert.NotEqual(
                PhraseRepository.FallbackPhrase,
                repository.RandomPhrase(character, category));
        }
    }

    [Fact]
    public void the_phrase_of_last_resort_is_the_documented_woof()
    {
        Assert.Equal("汪呜…", PhraseRepository.FallbackPhrase);
    }

    [Fact]
    public void the_resolver_returns_the_phrase_of_last_resort_for_an_unknown_key()
    {
        // The third fallback tier is defensive: every category the public API
        // can express is covered by the built-in library, so an unknown key can
        // only be reached through the private resolver. This test pins that
        // last line of defence explicitly.
        var repository = new PhraseRepository(null);
        var resolver = typeof(PhraseRepository).GetMethod(
            "ResolvePool",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(resolver);

        var pool = (string[])resolver!.Invoke(repository, new object[] { "MALTESE:not_a_category" })!;

        Assert.Equal(new[] { PhraseRepository.FallbackPhrase }, pool);
    }

    [Fact]
    public void phrase_keys_use_the_persisted_character_name_and_the_category_key()
    {
        Assert.Equal("MALTESE:head_pat", PhraseRepository.BuildKey(PuppyCharacter.Maltese, PhraseCategory.HeadPat));
        Assert.Equal(
            "GOLDEN_RETRIEVER:sedentary_reminder",
            PhraseRepository.BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.SedentaryReminder));
    }

    [Fact]
    public void parse_asset_json_maps_roles_categories_and_trims_the_phrases()
    {
        const string json = """
            {
              "MALTESE": {
                "switch_in": ["  汪呜！本小狗登场♡  ", ""],
                "head_pat": ["呜哇…再摸一下嘛！"]
              },
              "GOLDEN_RETRIEVER": {
                "low_battery": ["呜…电量快见底了，主人记得充电哦。"]
              }
            }
            """;

        var parsed = PhraseRepository.ParseAssetJson(json);

        Assert.Equal(
            new[] { "汪呜！本小狗登场♡" },
            parsed[PhraseRepository.BuildKey(PuppyCharacter.Maltese, PhraseCategory.SwitchIn)]);
        Assert.Equal(
            new[] { "呜哇…再摸一下嘛！" },
            parsed[PhraseRepository.BuildKey(PuppyCharacter.Maltese, PhraseCategory.HeadPat)]);
        Assert.Equal(
            new[] { "呜…电量快见底了，主人记得充电哦。" },
            parsed[PhraseRepository.BuildKey(PuppyCharacter.GoldenRetriever, PhraseCategory.LowBattery)]);
    }

    [Fact]
    public void parse_asset_json_returns_an_empty_library_for_broken_input()
    {
        Assert.Empty(PhraseRepository.ParseAssetJson(string.Empty));
        Assert.Empty(PhraseRepository.ParseAssetJson("not json"));
        Assert.Empty(PhraseRepository.ParseAssetJson("[1, 2, 3]"));
    }
}
