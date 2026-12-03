using System;
using System.Text;
using LinePuppyDuo.Core.Settings;
using Xunit;

namespace LinePuppyDuo.Tests.Settings;

/// <summary>
/// Guards the payload format of a stored secret.
/// </summary>
/// <remarks>
/// The Kotlin original (<c>SecretBox.kt</c>) needs the Android Keystore and
/// therefore has no JVM unit test; the Windows port splits the format (which
/// is pure) from the encryption (which lives in the platform layer), so the
/// format can be tested here.
/// </remarks>
public class SecretPayloadTest
{
    [Fact]
    public void the_protected_payload_does_not_contain_the_plaintext()
    {
        var protector = new PlainSecretProtector();

        var payload = SecretPayload.Protect(protector, "sk-secret-1234567890");

        Assert.NotEmpty(payload);
        Assert.DoesNotContain("sk-secret-1234567890", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void unprotect_restores_the_plaintext()
    {
        var protector = new PlainSecretProtector();
        var payload = SecretPayload.Protect(protector, "sk-secret-1234567890");

        Assert.Equal("sk-secret-1234567890", SecretPayload.Unprotect(protector, payload));
    }

    [Fact]
    public void a_garbage_payload_returns_an_empty_string()
    {
        var protector = new PlainSecretProtector();

        Assert.Equal(string.Empty, SecretPayload.Unprotect(protector, "garbage"));
        Assert.Equal(string.Empty, SecretPayload.Unprotect(protector, "!!!not base64!!!"));
        Assert.Equal(string.Empty, SecretPayload.Unprotect(protector, string.Empty));
    }

    [Fact]
    public void a_payload_shorter_than_the_minimum_length_returns_an_empty_string()
    {
        var protector = new PlainSecretProtector();
        var tooShort = Convert.ToBase64String(new byte[SecretPayload.MinimumPayloadBytes - 1]);

        Assert.Equal(string.Empty, SecretPayload.Unprotect(protector, tooShort));
        Assert.False(SecretPayload.TryDecodeGcmPayload(tooShort, out _, out _));
    }

    [Fact]
    public void an_empty_plaintext_is_not_protected()
    {
        var protector = new PlainSecretProtector();

        Assert.Equal(string.Empty, SecretPayload.Protect(protector, string.Empty));
    }

    [Fact]
    public void a_failing_protector_fails_closed()
    {
        Assert.Equal(string.Empty, SecretPayload.Protect(NullSecretProtector.Instance, "sk-secret"));
        Assert.Equal(string.Empty, SecretPayload.Unprotect(NullSecretProtector.Instance, "c2s="));
    }

    [Fact]
    public void a_protector_that_throws_does_not_break_the_caller()
    {
        Assert.Equal(string.Empty, SecretPayload.Protect(new ThrowingProtector(), "sk-secret"));
        Assert.Equal(
            string.Empty,
            SecretPayload.Unprotect(new ThrowingProtector(), "c2stLXNlY3JldC0xMjM0NTY3ODkw"));
    }

    [Fact]
    public void the_gcm_payload_keeps_the_iv_and_the_ciphertext()
    {
        var iv = new byte[SecretPayload.GcmIvBytes];
        for (var i = 0; i < iv.Length; i++)
        {
            iv[i] = (byte)i;
        }

        var ciphertext = Encoding.UTF8.GetBytes("ciphertext-with-the-tag");
        var payload = SecretPayload.EncodeGcmPayload(iv, ciphertext);

        Assert.True(SecretPayload.TryDecodeGcmPayload(payload, out var decodedIv, out var decodedCiphertext));
        Assert.Equal(iv, decodedIv);
        Assert.Equal(ciphertext, decodedCiphertext);
    }

    /// <summary>A protector that always throws, used to prove the fail closed policy.</summary>
    private sealed class ThrowingProtector : ISecretProtector
    {
        public string Protect(string plaintext) => throw new InvalidOperationException("boom");

        public string Unprotect(string payload) => throw new InvalidOperationException("boom");
    }
}
