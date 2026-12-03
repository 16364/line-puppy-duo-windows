using System.Globalization;

namespace LinePuppyDuo.Core.Net;

/// <summary>
/// Normalizes the configured base URL into a chat completions endpoint and
/// decides whether the transport may be used at all.
///
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/network/OpenAiSseClient.kt</c>.
/// The rule table and every branch are unchanged - this class is pure logic
/// and must not drift between the two ports.
/// </summary>
public static class EndpointResolver
{
    /// <summary>
    /// Normalizes a base URL into an OpenAI-compatible endpoint.
    ///
    /// <c>.../v1</c> and <c>.../v1/</c> both become <c>.../v1/chat/completions</c>.
    /// </summary>
    /// <param name="baseUrl">The base URL from the settings.</param>
    /// <returns>The endpoint, or an empty string when the URL is blank.</returns>
    public static string EndpointFor(string? baseUrl)
    {
        // A null URL is a blank URL: the caller gets an empty endpoint and can
        // report "no endpoint configured" instead of a null reference in the
        // middle of the SSE setup.
        var trimmed = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        if (trimmed.EndsWith("/chat/completions", StringComparison.Ordinal))
        {
            return trimmed;
        }

        // Forgiving normalization for common providers. If the user typed
        // only the host, the /v1 path is almost always required; OpenRouter
        // is the exception with /api/v1.
        string host = string.Empty;
        string path = string.Empty;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            host = uri.Host.ToLowerInvariant();
            path = uri.AbsolutePath;
        }

        var hostOnly = string.IsNullOrWhiteSpace(path) || path == "/";
        if (hostOnly)
        {
            if (host == "openrouter.ai")
            {
                return trimmed + "/api/v1/chat/completions";
            }

            if (host == "api.openai.com" ||
                host == "api.deepseek.com" ||
                host == "api.moonshot.cn" ||
                host == "api.moonshot.ai" ||
                host == "dashscope.aliyuncs.com" ||
                host == "localhost" ||
                host == "127.0.0.1" ||
                host.StartsWith("192.168.", StringComparison.Ordinal) ||
                host.StartsWith("10.", StringComparison.Ordinal) ||
                host.StartsWith("172.", StringComparison.Ordinal))
            {
                return trimmed + "/v1/chat/completions";
            }

            return trimmed + "/chat/completions";
        }

        return trimmed + "/chat/completions";
    }

    /// <summary>
    /// Plain HTTP is only allowed for loopback and private LAN addresses, which
    /// covers a locally running Ollama. Everything else must use https so the
    /// bearer token is never sent in the clear.
    ///
    /// A network security config cannot express this: its <c>&lt;domain&gt;</c>
    /// elements do not support CIDR ranges, so private LAN addresses cannot be
    /// listed there and the check has to happen here.
    /// </summary>
    /// <param name="endpoint">The endpoint that would be contacted.</param>
    /// <returns><see langword="true"/> when the transport may be used.</returns>
    public static bool IsTransportAllowed(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        if (scheme == "https")
        {
            return true;
        }

        if (scheme != "http")
        {
            return false;
        }

        return IsLocalHost(uri.Host);
    }

    /// <summary>
    /// Decides whether a host belongs to the loopback or to a private LAN.
    /// </summary>
    /// <param name="host">The host part of the endpoint.</param>
    /// <returns><see langword="true"/> for local addresses.</returns>
    public static bool IsLocalHost(string host)
    {
        var h = host.ToLowerInvariant();
        if (h.Length >= 2 && h[0] == '[' && h[h.Length - 1] == ']')
        {
            h = h.Substring(1, h.Length - 2);
        }

        if (h.Length == 0)
        {
            return false;
        }

        if (h == "localhost" || h.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return true;
        }

        if (h == "::1" || h == "0:0:0:0:0:0:0:1")
        {
            return true;
        }

        if (h == "10.0.2.2")
        {
            return true; // Android emulator host loopback
        }

        // IPv4 loopback and private ranges: 127/8, 10/8, 172.16/12,
        // 192.168/16, plus the link-local 169.254/16 used by some local
        // gateways.
        //
        // 127/8 is what "local Ollama on this machine" looks like in
        // practice; the Kotlin original forgot it even though its own
        // "insecure transport" error message tells the user that
        // http://127.0.0.1 is fine.
        var octets = new List<int>();
        foreach (var part in h.Split('.'))
        {
            if (TryParseOctet(part, out var value))
            {
                octets.Add(value);
            }
        }

        if (octets.Count != 4)
        {
            return false;
        }

        return octets[0] switch
        {
            127 => true,
            10 => true,
            192 => octets[1] == 168,
            172 => octets[1] >= 16 && octets[1] <= 31,
            169 => octets[1] == 254,
            _ => false,
        };
    }

    /// <summary>
    /// The Kotlin counterpart is <c>String.toIntOrNull()</c>: it accepts an
    /// optional sign and digits only, rejects whitespace and rejects values
    /// that do not fit into an <see cref="int"/>.
    /// </summary>
    private static bool TryParseOctet(string text, out int value)
    {
        value = 0;
        if (text.Length == 0)
        {
            return false;
        }

        var start = 0;
        if (text[0] == '+' || text[0] == '-')
        {
            start = 1;
        }

        if (start >= text.Length)
        {
            return false;
        }

        for (var index = start; index < text.Length; index++)
        {
            if (text[index] < '0' || text[index] > '9')
            {
                return false;
            }
        }

        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
