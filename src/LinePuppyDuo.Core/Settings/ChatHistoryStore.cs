using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Settings;

/// <summary>
/// Persistent multi-round chat history ("memory").
/// </summary>
/// <remarks>
/// <para>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/ChatHistoryStore.kt</c>.
/// The Kotlin original keeps the history in a third DataStore file
/// (<c>chat_history.preferences_pb</c>); the Windows port keeps the very same
/// codec (see <see cref="HistoryCodec"/>) but stores it in a plain text file
/// <c>%APPDATA%\LinePuppyDuo\chat_history.txt</c>.
/// </para>
/// <para>
/// The Kotlin class exposes the history as a <c>Flow</c>; the Windows port
/// exposes <see cref="Load"/> plus the mutating methods, because the file
/// system is the single source of truth and every caller reads the current
/// snapshot on demand.
/// </para>
/// </remarks>
public sealed class ChatHistoryStore
{
    /// <summary>Name of the file that holds the encoded history.</summary>
    public const string FileName = "chat_history.txt";

    private readonly string _path;
    private readonly object _gate = new();

    /// <summary>
    /// Creates a store for the given file.
    /// </summary>
    /// <param name="path">
    /// The file to use. When <c>null</c>,
    /// <c>%APPDATA%\LinePuppyDuo\chat_history.txt</c> is used.
    /// </param>
    public ChatHistoryStore(string? path = null)
    {
        _path = string.IsNullOrEmpty(path) ? DefaultPath() : path!;
    }

    /// <summary>The file the history is stored in.</summary>
    public string Path => _path;

    /// <summary>The default location of the history file.</summary>
    public static string DefaultPath() =>
        System.IO.Path.Combine(SettingsStore.DefaultDirectory(), FileName);

    /// <summary>
    /// Reads the persisted history.
    /// </summary>
    /// <returns>
    /// The stored messages, oldest first. A missing or corrupted file yields
    /// an empty list; the method never throws.
    /// </returns>
    public IReadOnlyList<ChatMessage> Load()
    {
        lock (_gate)
        {
            return ReadCore();
        }
    }

    /// <summary>
    /// Appends one message. Blank content is ignored, exactly like the Kotlin
    /// original.
    /// </summary>
    public void Append(ChatRole role, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        AppendAll(new[] { new ChatMessage(role, content) });
    }

    /// <summary>
    /// Appends a batch of messages. Blank content is <em>not</em> filtered
    /// here - the Kotlin original does not filter it either.
    /// </summary>
    public void AppendAll(IEnumerable<ChatMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        lock (_gate)
        {
            var current = new List<ChatMessage>(ReadCore());
            current.AddRange(messages);

            while (current.Count > HistoryCodec.MaxStored)
            {
                current.RemoveAt(0);
            }

            WriteCore(HistoryCodec.Encode(current));
        }
    }

    /// <summary>Removes the whole history.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            try
            {
                if (System.IO.File.Exists(_path))
                {
                    System.IO.File.Delete(_path);
                }
            }
            catch (IOException)
            {
                // The Kotlin original removes the key from the DataStore; if
                // that fails the history simply stays as it is.
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (ArgumentException)
            {
                // A path that the file system rejects (an invalid character,
                // a device path): the history simply stays as it is.
            }
        }
    }

    /// <summary>Reads and decodes the history file; never throws.</summary>
    private IReadOnlyList<ChatMessage> ReadCore()
    {
        try
        {
            if (!System.IO.File.Exists(_path))
            {
                return Array.Empty<ChatMessage>();
            }

            return HistoryCodec.Decode(System.IO.File.ReadAllText(_path));
        }
        catch (IOException)
        {
            // A corrupted or unreadable file is treated like an empty history.
            return Array.Empty<ChatMessage>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<ChatMessage>();
        }
    }

    /// <summary>Writes the encoded history atomically.</summary>
    /// <remarks>
    /// A failure to write is not fatal: the round is already in the in-memory
    /// history, and the caller should not turn a successful answer into a
    /// "network error" just because the disk was full or the file was locked
    /// by another process.
    /// </remarks>
    private void WriteCore(string encoded)
    {
        try
        {
            var directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory!);
            }

            var temporary = _path + ".tmp";
            try
            {
                System.IO.File.WriteAllText(temporary, encoded);
                System.IO.File.Move(temporary, _path, overwrite: true);
            }
            finally
            {
                try
                {
                    if (System.IO.File.Exists(temporary))
                    {
                        System.IO.File.Delete(temporary);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
                catch (ArgumentException)
                {
                }
            }
        }
        catch (IOException)
        {
            // The history stays in memory; the next round tries again.
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (ArgumentException)
        {
        }
    }
}
