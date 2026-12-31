using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 发货账本（权益事实源，全系统唯一）。每个发放意图（采购 / 退款 / 补偿）一行，支付确认时先占位再投递；
/// 租约、退避、回执与操作人审计都在同一行上，履约进度只保存在这里。
/// <para>幂等：ux_fulfillment_idempotency 在数据库层保证 IdempotencyKey 全应用唯一，重复回调或重发不会重复入账；
/// 并发投递由 LeaseOwner + LeaseUntil 的条件更新仲裁，同一意图同一时刻只有一个持有者。</para>
/// </summary>
[SugarTable(null, "玩家订单履约")]
[SugarIndex("ux_fulfillment_idempotency", nameof(ApplicationId), OrderByType.Asc, nameof(IdempotencyKey), OrderByType.Asc, true)]
[SugarIndex("idx_fulfillment_order", nameof(OrderId), OrderByType.Asc)]
[SugarIndex("idx_fulfillment_due", nameof(Status), OrderByType.Asc, nameof(NextRetryAt), OrderByType.Asc)]
[IncrementTable]
public class GamePlayerOrderFulfillmentEntity : EntityBasic
{
    /// <summary>履约记录所属应用，订单及区服须属于同一应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 来源订单 Id（GamePlayerOrderEntity.Id）。
    /// </summary>
    [SugarColumn(ColumnDescription = "来源订单", DefaultValue = "0")]
    public long OrderId { get; set; }

    /// <summary>
    /// 支付渠道/Provider（alipay/apple/google/xsolla），来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "支付渠道", Length = EntityStringLength.Length256)]
    public string PayChannel { get; set; } = null!;

    /// <summary>
    /// 第三方支付交易号，来自订单。可空（无第三方交易号时幂等键退化为 order{OrderId}）。
    /// </summary>
    [SugarColumn(ColumnDescription = "第三方支付交易号", IsNullable = true)]
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 商品编号，来自订单 ProductId（业务唯一编号，十进制字符串）。
    /// </summary>
    [SugarColumn(ColumnDescription = "商品编号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string ProductId { get; set; } = null!;

    /// <summary>
    /// 角色 Id，来自订单。
    /// </summary>
    [SugarColumn(ColumnDescription = "玩家ID")]
    public string PlayerId { get; set; } = null!;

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
    public GamePlayerOrderFulfillmentTypeEnum Type { get; set; }

    /// <summary>
    /// 发放状态（Pending/InFlight/AwaitingReceipt/Success/Review/Voided）。
    /// </summary>
    [SugarColumn(ColumnDescription = "发放状态", DefaultValue = "0")]
    public GamePlayerOrderFulfillmentStatusEnum Status { get; set; }

    /// <summary>
    /// 幂等键，同时是发往游戏服的意图键。新建行的组成规则：
    /// <para>Purchase: purchase:{ApplicationId}:{订单公开单号}</para>
    /// <para>Refund: refund:{ApplicationId}:{订单公开单号}</para>
    /// <para>Compensate: compensate:{OrderId}:{OperatorId}:{Guid前12位}（人工补偿每次新记录，含操作人审计）</para>
    /// 历史行保留其生成时的键，不做改写。
    /// </summary>
    [SugarColumn(ColumnDescription = "幂等键", Length = EntityStringLength.Length512)]
    public string IdempotencyKey { get; set; } = null!;

    /// <summary>
    /// 最近一次失败或转人工的原因；成功结算后清空。
    /// </summary>
    [SugarColumn(ColumnDescription = "失败原因", Length = EntityStringLength.Length2048, IsNullable = true)]
    public string FailureReason { get; set; } = null!;

    /// <summary>与原订单绑定的游戏服应答原文，保留终局已发或未发的原始回执。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = StaticConfig.CodeFirst_BigString, ColumnDescription = "发放回执")]
    public string? ReceiverReceipt { get; set; }

    /// <summary>游戏服持久回执编号；只有字段全等的终局回执才填写。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256, ColumnDescription = "回执编号")]
    public string? ReceiptId { get; set; }

    /// <summary>游戏服确认发放或扣除已持久化的时刻（Unix 秒）。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "回执提交时刻")]
    public long? CommittedAt { get; set; }

    /// <summary>下一次允许投递或核对的 Unix 秒。仅 Pending 与 AwaitingReceipt 非空，其余状态为空。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "下次尝试时刻")]
    public long? NextRetryAt { get; set; }

    /// <summary>已投递次数。查询回执不计入；初次加三次重投后仍被明确拒绝即转人工。</summary>
    [SugarColumn(ColumnDescription = "投递次数", DefaultValue = "0")]
    public int AttemptCount { get; set; }

    /// <summary>首次投递时刻（Unix 秒），未投递为 0；用于判断是否超过转人工时限。</summary>
    [SugarColumn(ColumnDescription = "首次投递时刻", DefaultValue = "0")]
    public long FirstAttemptAt { get; set; }

    /// <summary>最近一次实际投递开始时刻（Unix 秒），核对不改写。</summary>
    [SugarColumn(ColumnDescription = "最近投递开始时刻", DefaultValue = "0")]
    public long LastAttemptAt { get; set; }

    /// <summary>最近一次投递返回时刻（Unix 秒）。零表示未观测到完成，禁止据否定回执再投。</summary>
    [SugarColumn(ColumnDescription = "最近投递完成时刻", DefaultValue = "0")]
    public long LastAttemptCompletedAt { get; set; }

    /// <summary>最近一次投递租约的唯一标识，区别于可复用的工作进程名称。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256, ColumnDescription = "最近投递租约标识")]
    public string? LastAttemptLease { get; set; }

    /// <summary>终局未发放回执的消费记录，最多 64 条且不淘汰。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = StaticConfig.CodeFirst_BigString, ColumnDescription = "已消费否定回执")]
    public string? ConsumedNegativeReceipts { get; set; }

    /// <summary>当前租约持有者；为空表示空闲。同一意图同一时刻只有一个持有者。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256, ColumnDescription = "租约持有者")]
    public string? LeaseOwner { get; set; }

    /// <summary>租约到期时刻（Unix 秒）；0 表示无租约。持有者崩溃后到期即可被接管。</summary>
    [SugarColumn(ColumnDescription = "租约到期", DefaultValue = "0")]
    public long LeaseUntil { get; set; }

    /// <summary>
    /// 操作人。0=系统自动（支付回调或后台循环）；&gt;0=人工操作（Admin 用户 Id）。
    /// </summary>
    [SugarColumn(ColumnDescription = "操作人", DefaultValue = "0")]
    public long OperatorId { get; set; }
}
