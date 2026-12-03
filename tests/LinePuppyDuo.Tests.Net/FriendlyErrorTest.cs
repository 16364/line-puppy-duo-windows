using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the two characters x nine error kinds matrix of
/// <see cref="FriendlyError"/> and the rule that the technical detail never
/// reaches the bubble.
/// </summary>
public class FriendlyErrorTest
{
    public static IEnumerable<object[]> ErrorKinds()
    {
        foreach (var kind in Enum.GetValues<ChatErrorKind>())
        {
            yield return new object[] { kind };
        }
    }

    [Theory]
    [MemberData(nameof(ErrorKinds))]
    public void every_error_kind_has_a_non_empty_bubble_for_both_characters(ChatErrorKind kind)
    {
        foreach (var character in Enum.GetValues<PuppyCharacter>())
        {
            var message = FriendlyError.For(character, kind);
            Assert.False(
                string.IsNullOrWhiteSpace(message),
                $"empty friendly error for {character}/{kind}");
        }
    }

    [Fact]
    public void errors_are_friendly_and_character_specific()
    {
        var maltese = FriendlyError.For(PuppyCharacter.Maltese, ChatErrorKind.Network);
        var golden = FriendlyError.For(PuppyCharacter.GoldenRetriever, ChatErrorKind.Network);

        // Mirrors the Kotlin ChatRepositoryTest expectations.
        Assert.Contains("汪呜", maltese, StringComparison.Ordinal);
        Assert.Contains("信号", golden, StringComparison.Ordinal);
        Assert.NotEqual(maltese, golden);
    }

    [Theory]
    [MemberData(nameof(ErrorKinds))]
    public void the_two_characters_use_different_wording_for_every_error_kind(ChatErrorKind kind)
    {
        var maltese = FriendlyError.For(PuppyCharacter.Maltese, kind);
        var golden = FriendlyError.For(PuppyCharacter.GoldenRetriever, kind);
        Assert.NotEqual(maltese, golden);
    }

    [Fact]
    public void the_technical_detail_is_never_shown_to_the_pet()
    {
        const string detail = "HTTP 500 {\"error\":\"secret internal stack trace\"}";
        foreach (var character in Enum.GetValues<PuppyCharacter>())
        {
            foreach (var kind in Enum.GetValues<ChatErrorKind>())
            {
                var message = FriendlyError.For(character, kind, detail);
                Assert.DoesNotContain("stack trace", message, StringComparison.Ordinal);
                Assert.DoesNotContain("HTTP 500", message, StringComparison.Ordinal);
            }
        }
    }
}
