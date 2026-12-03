using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;

namespace LinePuppyDuo.Core.Chat;

/// <summary>
/// Maps a technical failure to an in-character bubble.
///
/// Ported 1:1 from
/// <c>app/src/main/java/com/linepuppy/app/data/repository/ChatRepository.kt</c>.
/// The complete two characters x nine errors matrix is kept, including the
/// wording of every bubble.
/// </summary>
public static class FriendlyError
{
    /// <summary>
    /// Returns the bubble text for a character and an error kind.
    /// </summary>
    /// <param name="character">The pet that speaks the bubble.</param>
    /// <param name="kind">The failure category.</param>
    /// <param name="detail">
    /// The technical detail of the failure. The Kotlin original accepts the
    /// parameter but never puts it into the bubble - a raw stack trace or an
    /// HTTP body must never reach the pet - so the port does the same.
    /// </param>
    /// <returns>The bubble text.</returns>
    public static string For(PuppyCharacter character, ChatErrorKind kind, string detail = "") =>
        character switch
        {
            PuppyCharacter.Maltese => kind switch
            {
                ChatErrorKind.MissingApiKey or ChatErrorKind.InvalidUrl =>
                    "哼，主人还没给我接好信号线啦，点我一下去设置里填 API 配置！",
                ChatErrorKind.InsecureTransport =>
                    "呜…这个地址没锁门（不是 https），我的小秘密会被人看见的！去设置里换成 https 吧～",
                ChatErrorKind.Unauthorized => "呜…钥匙好像不对，主人再检查一下 API Key 好不好？",
                ChatErrorKind.RateLimited => "哼哼，问得太快啦，让我喘口气再聊嘛～",
                ChatErrorKind.Timeout or ChatErrorKind.Network =>
                    "汪呜！信号被外星人抓走啦，主人快看看网络～",
                ChatErrorKind.Http => "呜…服务器打喷嚏了，等一会儿再试嘛。",
                ChatErrorKind.EmptyResponse => "哼，这次居然没憋出一句话，再问一次嘛！",
                _ => string.Empty,
            },
            PuppyCharacter.GoldenRetriever => kind switch
            {
                ChatErrorKind.MissingApiKey or ChatErrorKind.InvalidUrl =>
                    "嘿嘿…主人还没配置 API 呢，点我一下去设置里填好就能聊天啦～",
                ChatErrorKind.InsecureTransport =>
                    "汪…这个门没上锁（不是 https），会被别人偷看的！去设置里改一下好不好～",
                ChatErrorKind.Unauthorized => "呜…钥匙好像不太对，主人帮我看看好不好？",
                ChatErrorKind.RateLimited => "汪~ 消息太多啦，等我慢慢回你…",
                ChatErrorKind.Timeout or ChatErrorKind.Network =>
                    "信号好像走丢了，主人检查一下网络嘛～",
                ChatErrorKind.Http => "服务器有点忙，我们等会儿再聊～",
                ChatErrorKind.EmptyResponse => "嘿嘿…这次脑子空白了，再和我说一次嘛。",
                _ => string.Empty,
            },
            _ => string.Empty,
        };
}
