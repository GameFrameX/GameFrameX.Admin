namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// code2Session 的结果。成功时携带 openid 与 session_key；失败时携带微信错误码与文案。
/// </summary>
/// <remarks>
/// The result of code2Session. A success carries the openid and the session key; a failure carries the WeChat error code and message.
/// </remarks>
public sealed class WeChatMiniGameIdentityResult
{
    /// <summary>
    /// 是否成功。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether the call succeeded.
    /// </remarks>
    /// <value>是否成功 / Whether the call succeeded</value>
    public bool Success { get; init; }

    /// <summary>
    /// 玩家 openid。
    /// </summary>
    /// <remarks>
    /// Gets the player openid.
    /// </remarks>
    /// <value>玩家 openid / Player openid</value>
    public string OpenId { get; init; } = string.Empty;

    /// <summary>
    /// 玩家 session_key（服务端秘密）。
    /// </summary>
    /// <remarks>
    /// Gets the player session key (a server-side secret).
    /// </remarks>
    /// <value>玩家 session_key / Player session key</value>
    public string SessionKey { get; init; } = string.Empty;

    /// <summary>
    /// unionid；微信未返回时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets the unionid; an empty string when WeChat returns none.
    /// </remarks>
    /// <value>微信 unionid / WeChat unionid</value>
    public string UnionId { get; init; } = string.Empty;

    /// <summary>
    /// 微信错误码；未取得错误码时为 0。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat error code; 0 when no error code was obtained.
    /// </remarks>
    /// <value>微信错误码 / WeChat error code</value>
    public int ErrorCode { get; init; }

    /// <summary>
    /// 微信错误文案；未取得时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat error message; an empty string when none was obtained.
    /// </remarks>
    /// <value>微信错误文案 / WeChat error message</value>
    public string ErrorMessage { get; init; } = string.Empty;
}
