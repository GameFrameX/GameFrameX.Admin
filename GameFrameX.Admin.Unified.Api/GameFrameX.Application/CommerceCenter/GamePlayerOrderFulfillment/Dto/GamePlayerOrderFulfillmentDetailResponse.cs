using GameFrameX.Core.Export;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;

/// <summary>
/// 玩家订单履约输出参数。投影字段与实体同名：
/// 发放类型与状态、幂等键、失败原因、投递次数与下次尝试时刻、回执、订单快照（OrderId/PayChannel/ProviderTransactionId/ProductId/PlayerId/AreaId/AccountId/Amount）与审计列。
/// </summary>
public class GamePlayerOrderFulfillmentDetailResponse : IBasePageResponse<Entity.Business.Game.GamePlayerOrderFulfillmentEntity>
{
    /// <summary>
    /// Id
    /// </summary>
    [ExportIgnore]
    public long Id { get; set; }

    /// <summary>
    /// 来源订单 Id（GamePlayerOrderEntity.Id）。
    /// </summary>
    public long OrderId { get; set; }

    /// <summary>
    /// 支付渠道/Provider（alipay/apple/google/xsolla），来自订单。
    /// </summary>
    public string PayChannel { get; set; } = null!;

    /// <summary>
    /// 第三方支付交易号，来自订单。
    /// </summary>
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 商品编号，来自订单 ProductId（业务唯一编号，十进制字符串）。
    /// </summary>
    public string ProductId { get; set; } = null!;

    /// <summary>
    /// 角色 Id，来自订单。
    /// </summary>
    public string PlayerId { get; set; } = null!;

    /// <summary>
    /// 区服 Id，来自订单。
    /// </summary>
    public long AreaId { get; set; }

    /// <summary>
    /// 账号，来自订单。
    /// </summary>
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 金额（分），来自订单。
    /// </summary>
    public uint Amount { get; set; }

    /// <summary>
    /// 道具明细 JSON（PropertyItemResponse[] 序列化），来自订单 Content 反序列化的 RewardsItem。
    /// </summary>
    [ExportIgnore]
    public string ItemsJson { get; set; } = null!;

    /// <summary>
    /// 发放类型（Purchase/Refund/Compensate）。
    /// </summary>
    public GamePlayerOrderFulfillmentTypeEnum Type { get; set; }

    /// <summary>
    /// 发放状态（Pending/InFlight/AwaitingReceipt/Success/Review/Voided）。
    /// </summary>
    public GamePlayerOrderFulfillmentStatusEnum Status { get; set; }

    /// <summary>
    /// 幂等键。
    /// </summary>
    public string IdempotencyKey { get; set; } = null!;

    /// <summary>
    /// 最近一次失败或转人工的原因；成功结算后为空。
    /// </summary>
    [ExportIgnore]
    public string FailureReason { get; set; } = null!;

    /// <summary>仅供列表和详情投影判定，禁止输出历史内容。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ConsumedNegativeReceipts { get; set; }

    /// <summary>账本处置，由服务端统一判定。</summary>
    [SugarColumn(IsIgnore = true)]
    [ExportIgnore]
    public string Disposition => FulfillmentReasons.Classify(new Entity.Business.Game.GamePlayerOrderFulfillmentEntity
    {
        Status = Status,
        AttemptCount = AttemptCount,
        FailureReason = FailureReason,
        ConsumedNegativeReceipts = ConsumedNegativeReceipts,
    }) switch
    {
        FulfillmentReasons.Disposition.Redeliverable => "redeliverable",
        FulfillmentReasons.Disposition.ReconcileOnly => "reconcile-only",
        FulfillmentReasons.Disposition.Settled => "settled",
        _ => "blocked",
    };

    /// <summary>已投递次数。初次加三次重投仍未发出即转人工。</summary>
    [ExportIgnore]
    public int AttemptCount { get; set; }

    /// <summary>首次投递时刻（Unix 秒），未投递为 0。</summary>
    [ExportIgnore]
    public long FirstAttemptAt { get; set; }

    /// <summary>下一次允许投递或核对的 Unix 秒；仅发放意图与待核对状态非空。</summary>
    [ExportIgnore]
    public long? NextRetryAt { get; set; }

    /// <summary>游戏服持久回执编号；只有字段全等的终局回执才填写。</summary>
    [ExportSensitive]
    public string? ReceiptId { get; set; }

    /// <summary>游戏服确认发放或扣除已持久化的时刻（Unix 秒）。</summary>
    [ExportIgnore]
    public long? CommittedAt { get; set; }

    /// <summary>
    /// 操作人。0=系统自动（支付回调或后台循环）；&gt;0=人工操作（Admin 用户 Id）。
    /// </summary>
    public long OperatorId { get; set; }

    /// <summary>
    /// 是否启用
    /// </summary>
    [ExportIgnore]
    public bool? IsEnabled { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public long CreatedTime { get; set; }

    /// <summary>
    /// 创建人
    /// </summary>
    [ExportIgnore]
    public string? CreatedName { get; set; }

    /// <summary>
    /// 更新时间
    /// </summary>
    [ExportIgnore]
    public long? UpdateTime { get; set; }

    /// <summary>
    /// 更新人
    /// </summary>
    [ExportIgnore]
    public string? UpdatedName { get; set; }

    /// <summary>
    /// 行版本号（乐观锁）
    /// </summary>
    [ExportIgnore]
    public long? RowVersion { get; set; }
}
