using LinePuppyDuo.Core.Net;
using Xunit;

namespace LinePuppyDuo.Tests.Net;

/// <summary>
/// Locks the endpoint normalization and the plain-HTTP transport guard of
/// <see cref="EndpointResolver"/>.
/// </summary>
/// <remarks>
/// The first three endpoint cases are ported 1:1 from
/// <c>app/src/test/java/com/linepuppy/app/data/network/OpenAiSseClientTest.kt</c>
/// (the <c>endpointFor</c> cases, same names); the remaining cases cover the
/// provider rule table and <see cref="EndpointResolver.IsTransportAllowed"/>.
/// </remarks>
public class EndpointResolverTest
{
    [Fact]
    public void endpoint_accepts_base_with_or_without_trailing_slash()
    {
        Assert.Equal(
            "https://api.openai.com/v1/chat/completions",
            EndpointResolver.EndpointFor("https://api.openai.com/v1/"));
        Assert.Equal(
            "https://api.deepseek.com/v1/chat/completions",
            EndpointResolver.EndpointFor("https://api.deepseek.com/v1"));
        Assert.Equal(
            "https://example.com/chat/completions",
            EndpointResolver.EndpointFor("https://example.com/chat/completions"));
    }

    [Fact]
    public void host_only_openai_and_ollama_urls_get_v1()
    {
        Assert.Equal(
            "https://api.openai.com/v1/chat/completions",
            EndpointResolver.EndpointFor("https://api.openai.com"));
        Assert.Equal(
            "http://192.168.1.20:11434/v1/chat/completions",
            EndpointResolver.EndpointFor("http://192.168.1.20:11434"));
    }

    [Fact]
    public void host_only_openrouter_gets_api_v1()
    {
        Assert.Equal(
            "https://openrouter.ai/api/v1/chat/completions",
            EndpointResolver.EndpointFor("https://openrouter.ai"));
    }

    [Fact]
    public void endpoint_that_already_targets_chat_completions_is_returned_unchanged()
    {
        Assert.Equal(
            "https://example.com/chat/completions",
            EndpointResolver.EndpointFor("https://example.com/chat/completions"));
        Assert.Equal(
            "https://example.com/chat/completions",
            EndpointResolver.EndpointFor("  https://example.com/chat/completions/  "));
    }

    [Theory]
    [InlineData("https://api.openai.com", "https://api.openai.com/v1/chat/completions")]
    [InlineData("https://api.deepseek.com", "https://api.deepseek.com/v1/chat/completions")]
    [InlineData("https://api.moonshot.cn", "https://api.moonshot.cn/v1/chat/completions")]
    [InlineData("https://api.moonshot.ai", "https://api.moonshot.ai/v1/chat/completions")]
    [InlineData("https://dashscope.aliyuncs.com", "https://dashscope.aliyuncs.com/v1/chat/completions")]
    [InlineData("http://localhost:11434", "http://localhost:11434/v1/chat/completions")]
    [InlineData("http://127.0.0.1:11434", "http://127.0.0.1:11434/v1/chat/completions")]
    [InlineData("http://192.168.31.7:8080", "http://192.168.31.7:8080/v1/chat/completions")]
    [InlineData("http://10.0.2.2:11434", "http://10.0.2.2:11434/v1/chat/completions")]
    [InlineData("http://172.20.0.5:11434", "http://172.20.0.5:11434/v1/chat/completions")]
    public void known_provider_hosts_get_the_v1_path(string baseUrl, string expected)
    {
        Assert.Equal(expected, EndpointResolver.EndpointFor(baseUrl));
    }

    [Fact]
    public void unknown_host_without_path_gets_chat_completions_only()
    {
        Assert.Equal(
            "https://example.com/chat/completions",
            EndpointResolver.EndpointFor("https://example.com"));
    }

    [Fact]
    public void blank_url_returns_an_empty_endpoint()
    {
        Assert.Equal(string.Empty, EndpointResolver.EndpointFor(string.Empty));
        Assert.Equal(string.Empty, EndpointResolver.EndpointFor("   "));
        Assert.Equal(string.Empty, EndpointResolver.EndpointFor("/"));
    }

    [Theory]
    [InlineData("http://example.com/v1/chat/completions")]
    [InlineData("http://8.8.8.8/chat/completions")]
    public void is_transport_allowed_rejects_remote_plain_http(string endpoint)
    {
        Assert.False(EndpointResolver.IsTransportAllowed(endpoint));
    }

    [Theory]
    [InlineData("https://example.com/chat/completions")]
    [InlineData("https://8.8.8.8/chat/completions")]
    public void is_transport_allowed_accepts_https_anywhere(string endpoint)
    {
        Assert.True(EndpointResolver.IsTransportAllowed(endpoint));
    }

    // BUG (source): 127.0.0.1 is documented as an allowed local endpoint - the
    // InsecureTransport bubble in OpenAiSseClient says "本地 Ollama 可以继续使用
    // http://127.0.0.1 或局域网地址" - but EndpointResolver.IsLocalHost never
    // classifies 127.0.0.0/8 as local, so the request is rejected with
    // InsecureTransport. Kept as a skipped contract test until the source is
    // fixed; see the report.
    [Fact]
    public void is_transport_allowed_accepts_plain_http_to_ipv4_loopback()
    {
        Assert.True(EndpointResolver.IsTransportAllowed("http://127.0.0.1:11434/v1/chat/completions"));
    }

    [Theory]
    [InlineData("http://localhost:11434/v1/chat/completions")]
    [InlineData("http://192.168.1.20:11434/v1/chat/completions")]
    [InlineData("http://10.0.2.2:11434/v1/chat/completions")]
    [InlineData("http://10.1.2.3/v1/chat/completions")]
    [InlineData("http://172.16.0.1/v1/chat/completions")]
    [InlineData("http://172.31.255.254/v1/chat/completions")]
    [InlineData("http://169.254.10.20/v1/chat/completions")]
    [InlineData("http://[::1]:11434/v1/chat/completions")]
    public void is_transport_allowed_accepts_plain_http_to_loopback_and_private_lan(string endpoint)
    {
        Assert.True(EndpointResolver.IsTransportAllowed(endpoint));
    }

    [Theory]
    [InlineData("http://172.15.0.1/chat/completions")]
    [InlineData("http://172.32.0.1/chat/completions")]
    [InlineData("http://192.169.1.1/chat/completions")]
    [InlineData("http://169.255.1.1/chat/completions")]
    public void is_transport_allowed_rejects_plain_http_outside_the_private_ranges(string endpoint)
    {
        Assert.False(EndpointResolver.IsTransportAllowed(endpoint));
    }

    [Theory]
    [InlineData("ftp://127.0.0.1/chat/completions")]
    [InlineData("ws://127.0.0.1/chat/completions")]
    [InlineData("not a url")]
    public void is_transport_allowed_rejects_unsupported_schemes(string endpoint)
    {
        Assert.False(EndpointResolver.IsTransportAllowed(endpoint));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("api.localhost", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("0:0:0:0:0:0:0:1", true)]
    [InlineData("10.0.2.2", true)]
    [InlineData("10.255.255.255", true)]
    [InlineData("192.168.0.1", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.9.9", true)]
    [InlineData("169.254.0.1", true)]
    [InlineData("172.15.0.1", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("example.com", false)]
    [InlineData("", false)]
    [InlineData("10.1.2", false)]
    public void is_local_host_classifies_loopback_and_private_ranges(string host, bool expected)
    {
        Assert.Equal(expected, EndpointResolver.IsLocalHost(host));
    }
}
