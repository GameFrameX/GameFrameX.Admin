namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>回执核对请求（游戏服路由 query_player_send_item）。只读，不占用投递次数，也不得触发任何发放。</summary>
public sealed class GamePlayerOrderQueryDeliveryRequest
{
    /// <summary>账本行幂等键。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>订单公开单号。</summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>发放对象角色主键。</summary>
    public long PlayerId { get; set; }

    /// <summary>意图的道具摘要：游戏服按它校验回执是否属于本次意图，回执必须回显同一摘要。</summary>
    public string GrantDigest { get; set; } = string.Empty;
}
