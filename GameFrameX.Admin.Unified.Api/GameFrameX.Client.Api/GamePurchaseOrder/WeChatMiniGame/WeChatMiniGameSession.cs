using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 一次有效的微信小游戏会话。
/// </summary>
public sealed class WeChatMiniGameSession
{
    /// <summary>
    /// 微信 openid。
    /// </summary>
    public string OpenId { get; init; } = string.Empty;

    /// <summary>
    /// 明文 session_key。
    /// </summary>
    public string SessionKey { get; init; } = string.Empty;
}
