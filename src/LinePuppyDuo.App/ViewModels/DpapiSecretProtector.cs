using System.Security.Cryptography;
using System.Text;
using LinePuppyDuo.Core.Settings;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// The Windows counterpart of the Android Keystore: encrypts the API key with
/// DPAPI in the current-user scope.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LinePuppyDuo.Platform"/> cannot implement
/// <see cref="ISecretProtector"/> because it deliberately does not reference
/// <c>LinePuppyDuo.Core</c> (see the comment in its project file), and
/// <c>LinePuppyDuo.Core</c> cannot use DPAPI because it is platform
/// independent. The app layer is the only place that sees both, so the
/// protector lives here.
/// </para>
/// <para>
/// The stored payload keeps the Android shape
/// (<c>base64(iv || ciphertext || tag)</c>, 12 byte IV, 128 bit tag) so a
/// settings folder moved between the ports still has the expected layout. The
/// ciphertext itself is produced by <c>ProtectedData</c>, i.e. it is bound to
/// the Windows user account - a copied <c>secret.json</c> cannot be decrypted
/// by another user.
/// </para>
/// <para>Every failure degrades to an empty string, exactly like the core contract demands.</para>
/// </remarks>
public sealed class DpapiSecretProtector : ISecretProtector
{
    /// <summary>
    /// Optional entropy: DPAPI mixes it into the key, so a payload can only be
    /// read back by an application that knows the same constant.
    /// </summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LinePuppyDuo.Windows.v1");

    /// <summary>The shared instance.</summary>
    public static DpapiSecretProtector Instance { get; } = new();

    /// <inheritdoc />
    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return string.Empty;
        }

        try
        {
            var iv = RandomNumberGenerator.GetBytes(SecretPayload.GcmIvBytes);
            var plain = Encoding.UTF8.GetBytes(plaintext);
            var sealedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            return SecretPayload.EncodeGcmPayload(iv, sealedBytes);
        }
        catch
        {
            // Fail closed: the caller must not store the plaintext.
            return string.Empty;
        }
    }

    /// <inheritdoc />
    public string Unprotect(string payload)
    {
        try
        {
            if (!SecretPayload.TryDecodeGcmPayload(payload, out _, out var sealedBytes))
            {
                return string.Empty;
            }

            var plain = ProtectedData.Unprotect(sealedBytes, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return string.Empty;
        }
    }
}
