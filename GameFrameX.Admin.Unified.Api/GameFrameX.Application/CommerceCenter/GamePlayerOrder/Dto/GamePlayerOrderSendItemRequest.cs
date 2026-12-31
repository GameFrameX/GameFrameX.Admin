namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 发放请求（游戏服路由 req_player_send_item）。幂等键是账本行键，游戏服必须按键持久化回执：同一键重投返回同一回执，绝不重复发放。
/// </summary>
public sealed class GamePlayerOrderSendItemRequest
{
    /// <summary>账本行幂等键，同时是游戏服的意图键。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>应用主键。</summary>
    public long ApplicationId { get; set; }

    /// <summary>区服主键，请求只投递到该区游戏服。</summary>
    public long AreaId { get; set; }

    /// <summary>订单公开单号；回执必须原样带回。</summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>账号的十进制字符串。</summary>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>发放对象角色主键。</summary>
    public long PlayerId { get; set; }

    /// <summary>是否为充值发放。</summary>
    public bool IsRecharge { get; set; }

    /// <summary>商品 Id。</summary>
    public long ProductId { get; set; }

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

    /// <summary>是否沙盒发放。</summary>
    public bool IsSandbox { get; set; }

    /// <summary>类型化发放规格：订单 Content 原文（通用背包发放可为空）。含 <c>grantKind:"typed"</c> 时游戏服按规格 + ProductId + Amount 定位目录条目。</summary>
    public string GrantSpec { get; set; } = string.Empty;

    /// <summary>支付完成或 Admin 观测到支付的 Unix 秒；未知为 0。</summary>
    public long PaidAt { get; set; }

    /// <summary>渠道交易号（已确认的渠道流水）。</summary>
    public string TransactionReference { get; set; } = string.Empty;
}
