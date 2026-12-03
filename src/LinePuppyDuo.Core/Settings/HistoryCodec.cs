using System.Text;
using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Settings;

/// <summary>
/// The pure persistence codec of the chat history ("memory").
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from <c>app/src/main/java/com/linepuppy/app/data/ChatHistoryStore.kt</c>.
/// The Kotlin original uses a delimiter/escaping scheme encoded in pure Kotlin
/// (no JSON / Base64) so that the codec is unit-testable on the JVM without
/// Android stubs; the same holds here - the codec has no file system and no
/// platform dependency at all.
/// </para>
/// <para>
/// The stored format is
/// <c>ROLE (FIELD_SEP) escaped content (RECORD_SEP) ROLE (FIELD_SEP) ...</c>.
/// Inside the content the three control characters are escaped:
/// <c>ESC ESC</c> becomes <c>ESCAPE</c>, <c>ESC 'r'</c> becomes
/// <c>RECORD_SEP</c> and <c>ESC 'f'</c> becomes <c>FIELD_SEP</c>.
/// </para>
/// </remarks>
public static class HistoryCodec
{
    /// <summary>
    /// The maximum number of messages that are kept. Older messages are
    /// dropped from the front.
    /// </summary>
    public const int MaxStored = 120;

    /// <summary>Separates two records.</summary>
    public const char RecordSep = '\u0001';

    /// <summary>Separates the role from the content of a record.</summary>
    public const char FieldSep = '\u0003';

    /// <summary>Escapes the three control characters above.</summary>
    public const char Escape = '\u0002';

    /// <summary>
    /// The wire names of the roles, mapped back to the enum. A record whose
    /// role is not part of this map is dropped completely.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, ChatRole> RolesByWireName =
        BuildRoleMap();

    /// <summary>
    /// Encodes a message list into a single persisted string.
    /// </summary>
    /// <remarks>Pure codec, see <see cref="Decode"/> for the counterpart.</remarks>
    public static string Encode(IEnumerable<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var builder = new StringBuilder();
        foreach (var message in messages)
        {
            if (builder.Length > 0)
            {
                builder.Append(RecordSep);
            }

            builder.Append(message.Role.WireName());
            builder.Append(FieldSep);
            builder.Append(EscapeText(message.Content));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Decodes a persisted string back into a message list.
    /// </summary>
    /// <remarks>
    /// Never throws on bad input: an empty string, a string without any field
    /// separator and a record with an unknown role are all handled gracefully -
    /// the affected records are simply dropped.
    /// </remarks>
    public static IReadOnlyList<ChatMessage> Decode(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return Array.Empty<ChatMessage>();
        }

        var result = new List<ChatMessage>();
        foreach (var record in raw.Split(RecordSep))
        {
            var cut = record.IndexOf(FieldSep);
            if (cut < 0)
            {
                // No field separator: not a record at all.
                continue;
            }

            if (!RolesByWireName.TryGetValue(record.Substring(0, cut), out var role))
            {
                // Unknown role: the whole record is dropped.
                continue;
            }

            result.Add(new ChatMessage(role, UnescapeText(record.Substring(cut + 1))));
        }

        return result;
    }

    /// <summary>
    /// Escapes the three control characters of the format.
    /// </summary>
    private static string EscapeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case Escape:
                    builder.Append(Escape).Append(Escape);
                    break;
                case RecordSep:
                    builder.Append(Escape).Append('r');
                    break;
                case FieldSep:
                    builder.Append(Escape).Append('f');
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reverses <see cref="EscapeText"/>. An unknown escape sequence drops the
    /// escape character and keeps the following character - the behaviour of
    /// the Kotlin original.
    /// </summary>
    private static string UnescapeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == Escape && i + 1 < text.Length)
            {
                switch (text[i + 1])
                {
                    case 'r':
                        builder.Append(RecordSep);
                        break;
                    case 'f':
                        builder.Append(FieldSep);
                        break;
                    case Escape:
                        builder.Append(Escape);
                        break;
                    default:
                        builder.Append(text[i + 1]);
                        break;
                }

                i += 2;
            }
            else
            {
                builder.Append(c);
                i++;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Builds the wire name to role map out of the enum itself, so that a new
    /// role is picked up automatically.
    /// </summary>
    private static IReadOnlyDictionary<string, ChatRole> BuildRoleMap()
    {
        var map = new Dictionary<string, ChatRole>(StringComparer.Ordinal);
        foreach (var role in Enum.GetValues<ChatRole>())
        {
            map[role.WireName()] = role;
        }

        return map;
    }
}
