namespace GameFrameX.Client.Api.GamePlayerOrder.Dto;

/// <summary>Apple 使用 StoreKit 2 交易号，Google 使用购买令牌。拒绝已退役的收据字段。</summary>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public class GamePlayerOrderVerifyRequest
{
    /// <summary>
    /// 玩家 id
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// 支付分包，必须大于 0、属于已验签应用且等于当前会话登录时绑定的分包；随请求体参与签名，缺失或不一致按 PackageIdentityRequired 拒绝
    /// </summary>
    public long PackageId { get; set; }

    /// <summary>
    /// 对外订单号
    /// </summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道（旧协议渠道号：100=Apple / 7=Google / 66=Amazon）
    /// </summary>
    public int PayChannel { get; set; }

    /// <summary>
    /// Google 购买令牌（PayChannel=7 时必填）
    /// </summary>
    public string? PurchaseToken { get; set; }

    /// <summary>
    /// 渠道交易号（Apple：StoreKit 2 必填；Google orderId）
    /// </summary>
    public string? TransactionId { get; set; }

    /// <summary>
    /// 渠道商品 ID
    /// </summary>
    public string? ProductId { get; set; }
}
