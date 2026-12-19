namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// code2Session 的结果。成功时携带 openid 与 session_key；失败时携带微信错误码与文案。
/// </summary>
public sealed class WeChatMiniGameIdentityResult
{
    /// <summary>
    /// 是否成功。
    /// </summary>
    public bool Success { get; init; }

    /// <summary>
    /// 玩家 openid。
    /// </summary>
    public string OpenId { get; init; } = string.Empty;

    /// <summary>
    /// 玩家 session_key（服务端秘密）。
    /// </summary>
    public string SessionKey { get; init; } = string.Empty;

    /// <summary>
    /// unionid。
    /// </summary>
    public string UnionId { get; init; } = string.Empty;

    /// <summary>
    /// 微信错误码。
    /// </summary>
    public int ErrorCode { get; init; }

    /// <summary>
    /// 微信错误文案。
    /// </summary>
    public string ErrorMessage { get; init; } = string.Empty;
}
