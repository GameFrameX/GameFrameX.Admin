namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 退款扣除请求（游戏服路由 req_player_refund_order）。按键幂等，重投返回同一回执，不重复扣除。
/// </summary>
public sealed class GamePlayerOrderRefundRequest
{
    /// <summary>账本行幂等键。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>应用主键。</summary>
    public long ApplicationId { get; set; }

    /// <summary>区服主键。</summary>
    public long AreaId { get; set; }

    /// <summary>账号的十进制字符串。</summary>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>扣除对象玩家主键。</summary>
    // 游戏服退款签名协议固定字段，见 fulfillment-wire-vectors.json。
    [System.Text.Json.Serialization.JsonPropertyName("PlayerId")]
    public long PlayerId { get; set; }

    /// <summary>是否为充值扣除。</summary>
    public bool IsRecharge { get; set; }

    /// <summary>商品 Id。</summary>
    public long ProductId { get; set; }

    /// <summary>订单公开单号；回执必须原样带回。</summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>道具快照，来自订单内容。</summary>
    public List<PropertyItemResponse> Items { get; set; } = new();

    /// <summary>意图的道具摘要（账本行道具明细规范 JSON 的 SHA-256）：游戏服按它把回执绑定到本次意图，回执必须回显同一摘要。</summary>
    public string GrantDigest { get; set; } = string.Empty;

    /// <summary>金额（分）。</summary>
    public uint Amount { get; set; }

    /// <summary>客户端渠道。</summary>
    public string Channel { get; set; } = string.Empty;

    /// <summary>支付渠道。</summary>
    public string PayChannel { get; set; } = string.Empty;

    /// <summary>客户端平台。</summary>
    public string Platform { get; set; } = string.Empty;

    /// <summary>是否沙盒扣除。</summary>
    public bool IsSandbox { get; set; }

    /// <summary>退款原因。</summary>
    public string Reason { get; set; } = string.Empty;
}
