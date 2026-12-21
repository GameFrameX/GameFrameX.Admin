namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>登录票据中的玩家标识与下单分包。</summary>
public abstract class PurchasePlayerRequest
{
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 请求分包，必须大于 0、属于已验签应用且等于当前会话登录时绑定的分包（小游戏令牌另须等于其分包声明）。
    /// </summary>
    /// <remarks>
    /// Request package; must be greater than zero, belong to the verified-signature application and match the package bound
    /// at login (mini-game tokens must additionally match their package claim).
    /// </remarks>
    public long PackageId { get; set; }
}
