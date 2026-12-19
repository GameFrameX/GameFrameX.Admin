namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的履约状态。只有追溯到游戏服持久回执才算授予或结算。
/// </summary>
/// <remarks>
/// Delivery states of player-direct purchase orders. Only a traceable persistent game-server receipt counts as granted or settled.
/// </remarks>
public static class PurchaseOrderDeliveryState
{
    /// <summary>
    /// 尚未产生待发意图。
    /// </summary>
    /// <remarks>
    /// No delivery intent exists yet.
    /// </remarks>
    public const string None = "none";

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
    /// 游戏服已持久授予并返回回执，本地尚未结算。
    /// </summary>
    /// <remarks>
    /// The game server persisted the grant and returned a receipt; local settlement is still pending.
    /// </remarks>
    public const string Granted = "granted";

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
