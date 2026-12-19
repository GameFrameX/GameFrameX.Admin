using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的待发意图（outbox）。支付确认时与支付事实同事务写入且键唯一；重试、核对与接管都以同一意图为准，不产生新键。
/// </summary>
/// <remarks>
/// Delivery intent (outbox) of a player-direct purchase order. Written in the same transaction as the payment fact with a unique key;
/// retries, verification and takeover all reuse the same intent and never create a new key.
/// </remarks>
[SugarTable(null, "玩家直连订单待发意图")]
[BusinessTable]
[SugarIndex("ux_game_purchase_order_fulfillment_key", nameof(ApplicationId), OrderByType.Asc, nameof(FulfillmentKey), OrderByType.Asc, true)]
[SugarIndex("idx_game_purchase_order_fulfillment_due", nameof(State), OrderByType.Asc, nameof(NextAttemptAt), OrderByType.Asc)]
public sealed class GamePurchaseOrderFulfillmentEntity : EntityBasic
{
    /// <summary>意图所属应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>下单时的服务端交易环境，随通知发送并参与签名目标。</summary>
    [SugarColumn(ColumnDescription = "交易环境", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = null!;

    /// <summary>订单区服，决定通知只投递到该区游戏服。</summary>
    [SugarColumn(ColumnDescription = "区服Id", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>直连订单内部主键。</summary>
    [SugarColumn(ColumnDescription = "直连订单Id", DefaultValue = "0")]
    public long PurchaseOrderId { get; set; }

    /// <summary>订单公开单号。</summary>
    [SugarColumn(ColumnDescription = "公开单号", Length = EntityStringLength.Length256)]
    public string PublicOrderId { get; set; } = null!;

    /// <summary>待发意图键，形如 purchase:{applicationId}:{publicOrderId}，全应用唯一。</summary>
    [SugarColumn(ColumnDescription = "待发意图键", Length = EntityStringLength.Length256)]
    public string FulfillmentKey { get; set; } = null!;

    /// <summary>稳定事件号：同一意图的每次合法重投都携带同一 eventId。</summary>
    [SugarColumn(ColumnDescription = "事件号", Length = EntityStringLength.Length256)]
    public string EventId { get; set; } = null!;

    /// <summary>
    /// 意图状态：pending、inFlight、awaitingReceipt、settled、review（见 <see cref="PurchaseOrderDeliveryState"/>）。
    /// awaitingReceipt 表示应答丢失或未知，不视为失败也不视为已发。
    /// </summary>
    [SugarColumn(ColumnDescription = "意图状态", Length = EntityStringLength.Length256)]
    public string State { get; set; } = null!;

    /// <summary>已投递次数。</summary>
    [SugarColumn(ColumnDescription = "投递次数", DefaultValue = "0")]
    public int AttemptCount { get; set; }

    /// <summary>下次允许投递或核对的时刻（UTC Unix 秒）。</summary>
    [SugarColumn(ColumnDescription = "下次尝试时刻", DefaultValue = "0")]
    public long NextAttemptAt { get; set; }

    /// <summary>首次投递时刻（UTC Unix 秒），用于判断是否超过转人工时限。</summary>
    [SugarColumn(ColumnDescription = "首次投递时刻", DefaultValue = "0")]
    public long FirstAttemptAt { get; set; }

    /// <summary>当前租约持有者；为空表示空闲。</summary>
    [SugarColumn(ColumnDescription = "租约持有者", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? LeaseOwner { get; set; }

    /// <summary>租约到期时刻（UTC Unix 秒）；0 表示无租约。崩溃后到期即可被接管。</summary>
    [SugarColumn(ColumnDescription = "租约到期", DefaultValue = "0")]
    public long LeaseUntil { get; set; }

    /// <summary>最近一次失败类型（如 transport、unknown、rejected、ack-mismatch、refund-freeze）。</summary>
    [SugarColumn(ColumnDescription = "最近失败类型", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? LastErrorCode { get; set; }

    /// <summary>游戏服持久回执编号；只有匹配回执才填写。</summary>
    [SugarColumn(ColumnDescription = "回执编号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ReceiptId { get; set; }

    /// <summary>回执携带的权益版本。</summary>
    [SugarColumn(ColumnDescription = "权益版本", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? EntitlementRevision { get; set; }

    /// <summary>最近一次游戏服应答原文（JSON）。</summary>
    [SugarColumn(ColumnDescription = "应答留档", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
    public string? LastAckJson { get; set; }
}
