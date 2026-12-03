using System.Text;

using LinePuppyDuo.Core.Model;

namespace LinePuppyDuo.Core.Net;

/// <summary>
/// Buffers the first few characters so a split action tag such as
/// "[" + "SIG" + "NATURE" + "]" is not shown as chat text.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/network/OpenAiSseClient.kt</c>.
/// The state machine, the <c>MAX_HEADER</c> bound and every branch are
/// unchanged - the class is pure logic and must not drift.
/// </remarks>
public sealed class TagHeaderBuffer
{
    /// <summary>
    /// The result of one <see cref="Feed"/> / <see cref="Finish"/> call.
    /// </summary>
    /// <param name="State">
    /// The animation state to trigger, or <see langword="null"/> when no tag
    /// was completed by this call.
    /// </param>
    /// <param name="Text">The body text that belongs to the chat bubble.</param>
    public readonly record struct Result(PuppyState? State, string Text);

    /// <summary>
    /// How many characters may be buffered while looking for the closing
    /// bracket before the buffer is treated as ordinary text.
    /// </summary>
    private const int MaxHeader = 16;

    private readonly StringBuilder _buffer = new();
    private bool _resolved;
    private bool _tagEmitted;
    private bool _bodyStarted;

    /// <summary>
    /// Feeds the next chunk of the answer into the buffer.
    /// </summary>
    /// <param name="chunk">The next chunk of the answer text.</param>
    /// <returns>
    /// The animation state (if a tag was completed) and the text that may be
    /// shown right away.
    /// </returns>
    public Result Feed(string chunk)
    {
        // A null chunk is an empty chunk: the parser must never throw on it.
        chunk ??= string.Empty;

        if (_resolved)
        {
            if (!_bodyStarted)
            {
                _bodyStarted = true;
                return new Result(null, chunk.TrimStart());
            }

            return new Result(null, chunk);
        }

        _buffer.Append(chunk);
        var first = IndexOfFirstNonWhitespace(_buffer);
        if (first < 0)
        {
            return new Result(null, string.Empty);
        }

        if (_buffer[first] != '[')
        {
            return ResolveAsText();
        }

        var close = _buffer.ToString().IndexOf(']', first + 1);
        if (close >= 0)
        {
            var rawTag = _buffer.ToString().Substring(first + 1, close - first - 1);
            var body = _buffer.ToString().Substring(close + 1).TrimStart();
            _buffer.Clear();
            _resolved = true;
            var state = ParseTag(rawTag);
            PuppyState? emitted = null;
            if (!_tagEmitted)
            {
                _tagEmitted = true;
                emitted = state;
            }

            _bodyStarted = body.Length > 0;
            return new Result(emitted, body);
        }

        if (_buffer.Length - first > MaxHeader)
        {
            return ResolveAsText();
        }

        return new Result(null, string.Empty);
    }

    /// <summary>
    /// Flushes a buffer that was never closed, e.g. because the stream ended
    /// in the middle of a tag.
    /// </summary>
    /// <returns>The flushed state and text.</returns>
    public Result Finish()
    {
        if (_resolved)
        {
            return new Result(null, string.Empty);
        }

        if (string.IsNullOrWhiteSpace(_buffer.ToString()))
        {
            return new Result(null, string.Empty);
        }

        return ResolveAsText();
    }

    /// <summary>
    /// The buffer is not a tag - everything that was collected is ordinary
    /// chat text.
    /// </summary>
    private Result ResolveAsText()
    {
        var text = _buffer.ToString().TrimStart();
        _buffer.Clear();
        _resolved = true;
        _bodyStarted = text.Length > 0;
        if (text.Length == 0)
        {
            return new Result(null, string.Empty);
        }

        PuppyState? state = null;
        if (!_tagEmitted)
        {
            _tagEmitted = true;
            state = PuppyState.Talking;
        }

        return new Result(state, text);
    }

    /// <summary>
    /// Maps the tag body to a pet state. An unknown tag degrades to
    /// <see cref="PuppyState.Talking"/> and is stripped from the text.
    /// </summary>
    private static PuppyState ParseTag(string rawTag) => rawTag.Trim().ToUpperInvariant() switch
    {
        "HAPPY" => PuppyState.Happy,
        "TALKING" => PuppyState.Talking,
        "EAT" => PuppyState.Eat,
        "SLEEP" => PuppyState.Sleep,
        "DIZZY" => PuppyState.Dizzy,
        "SIGNATURE" => PuppyState.Signature,
        "JUMP" => PuppyState.Jump,
        "SPIN" => PuppyState.Spin,
        "WAVE" => PuppyState.Wave,
        "LAUGH" => PuppyState.Laugh,
        _ => PuppyState.Talking,
    };

    /// <summary>
    /// The index of the first character that is not whitespace, or -1.
    /// </summary>
    private static int IndexOfFirstNonWhitespace(StringBuilder buffer)
    {
        for (var index = 0; index < buffer.Length; index++)
        {
            if (!char.IsWhiteSpace(buffer[index]))
            {
                return index;
            }
        }

        return -1;
    }
}
