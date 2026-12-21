namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 一次有效的微信小游戏会话，提供签名所需的 openid 与 session_key。
/// </summary>
/// <remarks>
/// A valid WeChat mini-game session, supplying the openid and the session key needed for signing.
/// </remarks>
public sealed class WeChatMiniGameSession
{
    /// <summary>
    /// 微信 openid。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat openid.
    /// </remarks>
    /// <value>微信 openid / WeChat openid</value>
    public string OpenId { get; init; } = string.Empty;

    /// <summary>
    /// 明文 session_key（服务端秘密）。
    /// </summary>
    /// <remarks>
    /// Gets the plain session key (a server-side secret).
    /// </remarks>
    /// <value>明文 session_key / Plain session key</value>
    public string SessionKey { get; init; } = string.Empty;
}
