namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单待发意图的状态，仅用于 <see cref="GamePurchaseOrderFulfillmentEntity.State"/>。订单行自身只保留 <see cref="Enum.OrderStatusEnum"/>。
/// </summary>
/// <remarks>
/// Delivery intent states of player-direct purchase orders, used only by the fulfillment intent row; the order row keeps OrderStatusEnum alone.
/// </remarks>
public static class PurchaseOrderDeliveryState
{
    /// <summary>
    /// 已付款并登记唯一待发意图，尚未投递。
    /// </summary>
    /// <remarks>
    /// Paid with a unique pending delivery intent that has not been dispatched yet.
    /// </remarks>
    public const string Pending = "pending";

    /// <summary>
    /// 通知已投递，等待游戏服应答。
    /// </summary>
    /// <remarks>
    /// Notification dispatched and awaiting the game-server acknowledgement.
    /// </remarks>
    public const string InFlight = "inFlight";

    /// <summary>
    /// 应答丢失或不明，等待按原意图键核对回执；不视为失败也不视为已发。
    /// </summary>
    /// <remarks>
    /// The acknowledgement was lost or unclear; waiting to verify the receipt by the original intent key. Treated as neither failed nor granted.
    /// </remarks>
    public const string AwaitingReceipt = "awaitingReceipt";

    /// <summary>
    /// 回执已核对并入账，履约终态。
    /// </summary>
    /// <remarks>
    /// The receipt was verified and booked; final delivery state.
    /// </remarks>
    public const string Settled = "settled";

    /// <summary>
    /// 需人工核对（例如过季、互斥档位已占、目录缺失），保留已付意图。
    /// </summary>
    /// <remarks>
    /// Requires manual review (for example an expired season, an occupied exclusive tier or a missing catalog) while the paid intent is kept.
    /// </remarks>
    public const string Review = "review";
}
