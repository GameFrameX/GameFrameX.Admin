using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 权益发货账本（权益事实源）。记录每一笔权益发放的完整生命周期：
/// 来源订单、Provider、商品、道具明细、角色/区服/账号、发放类型与状态、幂等键、失败原因、操作人审计。
/// <para>幂等：ux_fulfillment_idempotency 在数据库层保证 IdempotencyKey 全局唯一，重复回调/重发不重复入账。</para>
/// </summary>
[SugarTable(null, "权益发货账本")]
[SugarIndex("ux_fulfillment_idempotency", nameof(ApplicationId), OrderByType.Asc, nameof(IdempotencyKey), OrderByType.Asc, true)]
[SugarIndex("idx_fulfillment_order", nameof(OrderId), OrderByType.Asc)]
[BusinessTable]
[IncrementTable]
public class GameOrderFulfillmentEntity : EntityBasic
{
    /// <summary>履约记录所属应用，订单及区服须属于同一应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 来源订单 Id（GameOrderEntity.Id）。
    /// </summary>
    [SugarColumn(ColumnDescription = "来源订单", DefaultValue = "0")]
    public long OrderId { get; set; }

    /// <summary>
    /// 支付渠道/Provider（alipay/apple/google/xsolla），来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "支付渠道", Length = EntityStringLength.Length256)]
    public string PayChannel { get; set; } = null!;

    /// <summary>
    /// 第三方支付交易号，来自订单，组成幂等键。可空（无第三方交易号时幂等键退化为 order{OrderId}）。
    /// </summary>
    [SugarColumn(ColumnDescription = "第三方支付交易号", IsNullable = true)]
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 商品 Id，来自订单 Sku。
    /// </summary>
    [SugarColumn(ColumnDescription = "商品", DefaultValue = "0")]
    public long Sku { get; set; }

    /// <summary>
    /// 角色 Id，来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "角色ID")]
    public string RoleId { get; set; } = null!;

    /// <summary>
    /// 区服 Id，来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "区服ID", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 账号，来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "账号")]
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 金额（分），来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "金额", DefaultValue = "0")]
    public uint Amount { get; set; }

    /// <summary>
    /// 道具明细 JSON（PropertyItemResponse[] 序列化），来自订单 Content 反序列化的 RewardsItem。
    /// </summary>
    [SugarColumn(ColumnDescription = "道具明细", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string ItemsJson { get; set; } = null!;

    /// <summary>
    /// 发放类型（Purchase/Refund/Compensate）。
    /// </summary>
    [SugarColumn(ColumnDescription = "发放类型", DefaultValue = "0")]
    public FulfillmentTypeEnum Type { get; set; }

    /// <summary>
    /// 发放状态（Pending/Success/Failed/Voided）。
    /// </summary>
    [SugarColumn(ColumnDescription = "发放状态", DefaultValue = "0")]
    public FulfillmentStatusEnum Status { get; set; }

    /// <summary>
    /// 幂等键。组成规则：
    /// <para>Purchase: purchase:{PayChannel}:{ProviderTransactionId}（ProviderTransactionId 为空退化为 purchase:{PayChannel}:order{OrderId}）</para>
    /// <para>Refund: refund:{PayChannel}:{ProviderTransactionId}（同上退化规则）</para>
    /// <para>Compensate: compensate:{OrderId}:{OperatorId}:{Guid前12位}（人工补偿每次新记录，含操作人审计）</para>
    /// </summary>
    [SugarColumn(ColumnDescription = "幂等键", Length = EntityStringLength.Length512)]
    public string IdempotencyKey { get; set; } = null!;

    /// <summary>
    /// 失败原因（仅 Failed 状态写）。
    /// </summary>
    [SugarColumn(ColumnDescription = "失败原因", Length = EntityStringLength.Length2048, IsNullable = true)]
    public string FailureReason { get; set; } = null!;

    /// <summary>本次意图的出站协议。缺失的失败凭据一律待核；legacy 表示原发送无法证明携带稳定键。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256, ColumnDescription = "出站协议")]
    public string? DispatchProtocol { get; set; }

    /// <summary>与原订单绑定的只读接收凭证，保留终局未发或已发的原始核对结果。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = StaticConfig.CodeFirst_BigString, ColumnDescription = "发放回执")]
    public string? ReceiverReceipt { get; set; }

    /// <summary>独立核验的逐单累充证据，随本地结算保留。角色汇总不能替代此证据。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = StaticConfig.CodeFirst_BigString, ColumnDescription = "逐单累充证据")]
    public string? RechargeEvidence { get; set; }

    /// <summary>历史证据的逐单入账结论。空表示尚无可核验结论。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "历史累充已入账")]
    public bool? HistoricalCredit { get; set; }

    /// <summary>可信终局未授予后，必须经显式重试才能再次发送同一意图。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "须显式重试")]
    public bool? ExplicitRetry { get; set; }

    /// <summary>
    /// 操作人。0=系统自动（支付回调触发）；&gt;0=人工操作（Admin 用户 Id）。
    /// </summary>
    [SugarColumn(ColumnDescription = "操作人", DefaultValue = "0")]
    public long OperatorId { get; set; }
}