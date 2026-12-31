using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 订单渠道支付流水（支付事实账本）。每条渠道交易独立成行并以 (应用, 环境, 渠道, 商城域, 渠道交易号) 唯一；
/// 同时记录未绑定订单（回调先于映射到达）与金额/归属不符的隔离流水，供后续绑定与对账，绝不据此盲发。
/// 发货投递前必须能在此表找到与订单字段全等的已确认流水。
/// </summary>
/// <remarks>
/// Channel payment transaction ledger. Each channel transaction is one row, unique by (application, environment, channel, merchant scope, transaction id);
/// it also records unbound transactions (callbacks arriving before the order mapping) and isolated mismatching transactions for later
/// binding and reconciliation, and never drives a blind grant. A fulfillment may only be dispatched when a confirmed row matching the order exists.
/// </remarks>
[SugarTable(null, "订单渠道支付流水")]
[SugarIndex("ux_game_player_order_channel_transaction", nameof(ApplicationId), OrderByType.Asc, nameof(Environment), OrderByType.Asc, nameof(Channel), OrderByType.Asc, nameof(MerchantScope), OrderByType.Asc, nameof(ProviderTransactionId), OrderByType.Asc, true)]
[SugarIndex("idx_game_player_order_channel_transaction_order", nameof(OrderId), OrderByType.Asc)]
public sealed class GamePlayerOrderChannelTransactionEntity : EntityBasic
{
    /// <summary>
    /// 流水所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the transaction.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 流水发生时的服务端交易环境。
    /// </summary>
    /// <remarks>
    /// Server trade environment of the transaction.
    /// </remarks>
    [SugarColumn(ColumnDescription = "交易环境", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = null!;

    /// <summary>
    /// 支付渠道标识。
    /// </summary>
    /// <remarks>
    /// Payment channel identifier.
    /// </remarks>
    [SugarColumn(ColumnDescription = "支付渠道", Length = EntityStringLength.Length256)]
    public string Channel { get; set; } = null!;

    /// <summary>受信配置中支付应用与商户产品域的摘要。</summary>
    [SugarColumn(Length = EntityStringLength.Length256, DefaultValue = "")]
    public string MerchantScope { get; set; } = string.Empty;

    /// <summary>
    /// 渠道交易号。
    /// </summary>
    /// <remarks>
    /// Channel transaction identifier.
    /// </remarks>
    [SugarColumn(ColumnDescription = "渠道交易号", Length = EntityStringLength.Length256)]
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 渠道回调携带的商户单号；为空表示回调未带。
    /// </summary>
    /// <remarks>
    /// Merchant order number carried by the channel callback; null when absent.
    /// </remarks>
    [SugarColumn(ColumnDescription = "商户单号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? OutTradeNo { get; set; }

    /// <summary>
    /// 渠道报告的实付金额（整数最小货币单位）。
    /// </summary>
    /// <remarks>
    /// Amount paid as reported by the channel, in integer minor currency units.
    /// </remarks>
    [SugarColumn(ColumnDescription = "实付金额(分)", DefaultValue = "0")]
    public long AmountMinor { get; set; }

    /// <summary>
    /// 渠道报告的 ISO 4217 币种。
    /// </summary>
    /// <remarks>
    /// ISO 4217 currency reported by the channel.
    /// </remarks>
    [SugarColumn(ColumnDescription = "币种", Length = EntityStringLength.Length256)]
    public string Currency { get; set; } = null!;

    /// <summary>
    /// 渠道报告的支付成功时间（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Payment success time reported by the channel (UTC Unix seconds).
    /// </remarks>
    [SugarColumn(ColumnDescription = "渠道支付时间", DefaultValue = "0")]
    public long PaidAt { get; set; }

    /// <summary>
    /// 流水结论：confirmed 已确认入账、duplicate 重复通知、unbound 尚未绑定订单、mismatch 金额或归属不符被隔离、conflict 已绑定其他订单或订单已由其他交易支付。
    /// </summary>
    /// <remarks>
    /// Transaction outcome: confirmed (booked), duplicate (repeated notification), unbound (no order mapping yet),
    /// mismatch (amount or ownership mismatch, isolated) or conflict (bound to another order, or the order was paid by another transaction).
    /// </remarks>
    [SugarColumn(ColumnDescription = "流水结论", Length = EntityStringLength.Length256)]
    public string Result { get; set; } = null!;

    /// <summary>
    /// 绑定到的订单主键；未绑定为 0。
    /// </summary>
    /// <remarks>
    /// Primary key of the bound order; 0 when unbound.
    /// </remarks>
    [SugarColumn(ColumnDescription = "订单Id", DefaultValue = "0")]
    public long OrderId { get; set; }

    /// <summary>
    /// 回调原文留档（脱敏后的 JSON）。
    /// </summary>
    /// <remarks>
    /// Archived raw callback (redacted JSON).
    /// </remarks>
    [SugarColumn(ColumnDescription = "回调留档", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
    public string? RawPayloadJson { get; set; }
}
