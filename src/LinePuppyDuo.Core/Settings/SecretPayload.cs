using System.Text;

namespace LinePuppyDuo.Core.Settings;

/// <summary>
/// Encryption of a short lived secret (currently the OpenAI-compatible API
/// key).
///
/// <para>
/// The Kotlin original (<c>com/linepuppy/app/secret/SecretBox.kt</c>) talks to
/// the Android Keystore directly. The Windows port uses DPAPI
/// (<c>ProtectedData.Protect</c> with
/// <c>DataProtectionScope.CurrentUser</c>), which lives in
/// <c>LinePuppyDuo.Platform</c> (net8.0-windows) and therefore cannot be
/// referenced from this platform independent core project.
/// </para>
///
/// <para>
/// The contract is therefore reduced to this tiny interface: the platform
/// layer injects the real implementation, the core layer only knows the
/// payload format (see <see cref="SecretPayload"/>).
/// </para>
/// </summary>
public interface ISecretProtector
{
    /// <summary>
    /// Encrypts <paramref name="plaintext"/> and returns the payload that has
    /// to be stored on disk. Returns an empty string when the secret could
    /// not be encrypted - the caller must then fail closed and never store the
    /// plaintext.
    /// </summary>
    string Protect(string plaintext);

    /// <summary>
    /// Decrypts a payload produced by <see cref="Protect"/>. Returns an empty
    /// string for any failure; it must never throw and never fall back to the
    /// plaintext.
    /// </summary>
    string Unprotect(string payload);
}

/// <summary>
/// The payload format of a stored secret.
///
/// <para>
/// Ported 1:1 from <c>SecretBox.kt</c>: the stored payload is
/// <c>base64(iv || ciphertext || tag)</c> with a 12 byte IV and a 128 bit
/// authentication tag (AES-256/GCM, no AAD). On Android the key lives in the
/// non-exportable Android Keystore; on Windows the very same payload shape is
/// produced by DPAPI in the platform layer.
/// </para>
///
/// <para>
/// <b>Failure policy</b> (kept from the Kotlin original): every error path -
/// a missing key, a corrupted payload, a ciphertext that was restored from a
/// backup onto a different device - degrades to an empty string. The app must
/// never crash because a secret could not be read; the user simply re-enters
/// the API key.
/// </para>
/// </summary>
public static class SecretPayload
{
    /// <summary>Length of the GCM initialisation vector in bytes.</summary>
    public const int GcmIvBytes = 12;

    /// <summary>Length of the GCM authentication tag in bits.</summary>
    public const int GcmTagLengthBits = 128;

    /// <summary>Length of the GCM authentication tag in bytes.</summary>
    public const int GcmTagBytes = GcmTagLengthBits / 8;

    /// <summary>Size of the AES key in bits.</summary>
    public const int GcmKeySizeBits = 256;

    /// <summary>
    /// Smallest payload that can still hold a secret. The Kotlin original
    /// rejects every payload that is not longer than the 12 byte IV
    /// (<c>payload.size &lt;= GCM_IV_BYTES</c>).
    /// </summary>
    public const int MinimumPayloadBytes = GcmIvBytes + 1;

    /// <summary>
    /// Encrypts <paramref name="plaintext"/> with the given protector.
    /// </summary>
    /// <returns>
    /// The payload to store, or an empty string when the input was empty or
    /// the protector failed. The plaintext is never returned as a fallback -
    /// the caller has to fail closed instead.
    /// </returns>
    public static string Protect(ISecretProtector protector, string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return string.Empty;
        }

        try
        {
            return protector.Protect(plaintext) ?? string.Empty;
        }
        catch
        {
            // Includes an invalidated key / an unavailable provider.
            return string.Empty;
        }
    }

    /// <summary>
    /// Decrypts a payload with the given protector.
    /// </summary>
    /// <returns>
    /// The plaintext, or an empty string for any failure: an empty payload, a
    /// payload that is not valid base64, a payload that is shorter than
    /// <see cref="MinimumPayloadBytes"/> or a protector that refuses the
    /// payload. The method never throws and never falls back to the
    /// plaintext.
    /// </returns>
    public static string Unprotect(ISecretProtector protector, string payload)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return string.Empty;
        }

        try
        {
            if (!TryFromBase64(payload, out var bytes))
            {
                // Not a payload at all.
                return string.Empty;
            }

            if (bytes.Length < MinimumPayloadBytes)
            {
                // Android parity: "Encrypted payload is too short, treating it
                // as lost".
                return string.Empty;
            }

            return protector.Unprotect(payload) ?? string.Empty;
        }
        catch
        {
            // Corrupted payload, invalidated key, or a ciphertext that was
            // restored from a backup onto a device with a different key.
            return string.Empty;
        }
    }

    /// <summary>Encodes bytes as base64 (no line breaks).</summary>
    public static string ToBase64(byte[] bytes) => Convert.ToBase64String(bytes);

    /// <summary>
    /// Decodes base64 text. Whitespace inside the text is ignored, exactly
    /// like Android's <c>Base64.decode(text, Base64.DEFAULT)</c>.
    /// </summary>
    /// <returns><c>true</c> when the text was valid base64.</returns>
    public static bool TryFromBase64(string encoded, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();

        if (string.IsNullOrEmpty(encoded))
        {
            return false;
        }

        var buffer = new byte[((encoded.Length / 4) + 1) * 3];
        if (!Convert.TryFromBase64String(encoded, buffer, out var written))
        {
            return false;
        }

        bytes = new byte[written];
        Array.Copy(buffer, bytes, written);
        return true;
    }

    /// <summary>
    /// Builds the stored payload of the Kotlin original:
    /// <c>base64(iv || ciphertext || tag)</c>.
    /// </summary>
    public static string EncodeGcmPayload(byte[] iv, byte[] ciphertextAndTag)
    {
        ArgumentNullException.ThrowIfNull(iv);
        ArgumentNullException.ThrowIfNull(ciphertextAndTag);

        var payload = new byte[iv.Length + ciphertextAndTag.Length];
        iv.CopyTo(payload, 0);
        ciphertextAndTag.CopyTo(payload, iv.Length);
        return ToBase64(payload);
    }

    /// <summary>
    /// Splits a stored payload back into its IV and its ciphertext (including
    /// the authentication tag).
    /// </summary>
    /// <returns>
    /// <c>false</c> when the text is not valid base64 or when the payload is
    /// not longer than the 12 byte IV - such a payload is treated as lost.
    /// </returns>
    public static bool TryDecodeGcmPayload(
        string encoded,
        out byte[] iv,
        out byte[] ciphertextAndTag)
    {
        iv = Array.Empty<byte>();
        ciphertextAndTag = Array.Empty<byte>();

        if (!TryFromBase64(encoded, out var payload))
        {
            return false;
        }

        if (payload.Length < MinimumPayloadBytes)
        {
            return false;
        }

        iv = new byte[GcmIvBytes];
        Array.Copy(payload, 0, iv, 0, GcmIvBytes);

        ciphertextAndTag = new byte[payload.Length - GcmIvBytes];
        Array.Copy(payload, GcmIvBytes, ciphertextAndTag, 0, ciphertextAndTag.Length);
        return true;
    }
}

/// <summary>
/// Protector that does not encrypt anything: the payload is the plaintext in
/// base64.
/// </summary>
/// <remarks>
/// <para>
/// <b>TEST ONLY - DO NOT USE IN PRODUCTION.</b> This implementation provides no
/// confidentiality at all; anybody who can read the settings folder sees the
/// API key. Production code must use the DPAPI backed protector of
/// <c>LinePuppyDuo.Platform</c>.
/// </para>
/// <para>
/// The payload keeps the shape of the Android layout
/// (<c>base64(iv || ciphertext || tag)</c>) - the first 12 bytes are a
/// placeholder IV - so that the minimum payload length rule of
/// <see cref="SecretPayload"/> applies here as well.
/// </para>
/// </remarks>
public sealed class PlainSecretProtector : ISecretProtector
{
    /// <inheritdoc />
    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return string.Empty;
        }

        var body = Encoding.UTF8.GetBytes(plaintext);
        var payload = new byte[SecretPayload.GcmIvBytes + body.Length];
        body.CopyTo(payload, SecretPayload.GcmIvBytes);
        return SecretPayload.ToBase64(payload);
    }

    /// <inheritdoc />
    public string Unprotect(string payload)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return string.Empty;
        }

        if (!SecretPayload.TryFromBase64(payload, out var bytes))
        {
            return string.Empty;
        }

        if (bytes.Length <= SecretPayload.GcmIvBytes)
        {
            return string.Empty;
        }

        return Encoding.UTF8.GetString(
            bytes,
            SecretPayload.GcmIvBytes,
            bytes.Length - SecretPayload.GcmIvBytes);
    }
}

/// <summary>
/// Protector that refuses everything.
/// </summary>
/// <remarks>
/// Used when no platform protector was injected: encryption fails, so the
/// caller fails closed exactly like the Kotlin original does when the
/// Android Keystore refuses to produce a key.
/// </remarks>
public sealed class NullSecretProtector : ISecretProtector
{
    /// <summary>The shared instance.</summary>
    public static NullSecretProtector Instance { get; } = new();

    /// <inheritdoc />
    public string Protect(string plaintext) => string.Empty;

    /// <inheritdoc />
    public string Unprotect(string payload) => string.Empty;
}
