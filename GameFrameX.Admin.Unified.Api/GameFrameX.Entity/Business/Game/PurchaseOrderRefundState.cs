namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的退款状态。退款是关联原单的独立事件流，与支付、履约状态分开保存。
/// </summary>
/// <remarks>
/// Refund states of player-direct purchase orders. A refund is an independent event stream linked to the original order and is stored separately from payment and delivery states.
/// </remarks>
public static class PurchaseOrderRefundState
{
    /// <summary>
    /// 没有退款意图。
    /// </summary>
    /// <remarks>
    /// No refund intent.
    /// </remarks>
    public const string None = "none";

    /// <summary>
    /// 已发起退款，等待渠道确认。
    /// </summary>
    /// <remarks>
    /// Refund requested and waiting for channel confirmation.
    /// </remarks>
    public const string Requested = "requested";

    /// <summary>
    /// 渠道已确认退款。
    /// </summary>
    /// <remarks>
    /// Refund confirmed by the channel.
    /// </remarks>
    public const string Confirmed = "confirmed";

    /// <summary>
    /// 退款已复核并处理完毕。
    /// </summary>
    /// <remarks>
    /// Refund reviewed and handled.
    /// </remarks>
    public const string Reviewed = "reviewed";
}
