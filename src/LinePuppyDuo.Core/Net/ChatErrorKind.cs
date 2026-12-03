namespace LinePuppyDuo.Core.Net;

/// <summary>
/// The failure categories the chat layer can report.
///
/// The order and the meaning of every member are identical to the Kotlin
/// <c>ChatErrorKind</c> enum, because the friendly error bubbles and the
/// tests are keyed by these values.
/// </summary>
/// <remarks>
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/network/OpenAiSseClient.kt</c>.
/// </remarks>
public enum ChatErrorKind
{
    /// <summary>No API key was configured.</summary>
    MissingApiKey,

    /// <summary>The configured base URL is empty or cannot be turned into a request.</summary>
    InvalidUrl,

    /// <summary>A remote endpoint would be contacted over plain HTTP.</summary>
    InsecureTransport,

    /// <summary>The server rejected the API key (HTTP 401 / 403).</summary>
    Unauthorized,

    /// <summary>The server asked us to slow down (HTTP 429).</summary>
    RateLimited,

    /// <summary>The request ran into a timeout.</summary>
    Timeout,

    /// <summary>The connection failed.</summary>
    Network,

    /// <summary>The server answered with an error status or an error payload.</summary>
    Http,

    /// <summary>The server answered, but without any usable text.</summary>
    EmptyResponse,
}
