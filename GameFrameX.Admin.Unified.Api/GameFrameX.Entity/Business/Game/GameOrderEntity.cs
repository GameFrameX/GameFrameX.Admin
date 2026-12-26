using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 游戏订单
/// </summary>
[SugarTable(null, "游戏订单")]
[SugarIndex("ux_game_order_apple_transaction_id", nameof(ApplicationId), OrderByType.Asc, nameof(AppleTransactionId), OrderByType.Asc, true)]
// 同一应用内按渠道与交易号防重复处理；不同应用使用各自支付凭证。
[SugarIndex("ux_game_order_provider_transaction", nameof(ApplicationId), OrderByType.Asc, nameof(PayChannel), OrderByType.Asc, nameof(Environment), OrderByType.Asc, nameof(MerchantScope), OrderByType.Asc, nameof(ProviderTransactionId), OrderByType.Asc, true)]
[SugarIndex("ux_game_order_report_key", nameof(ApplicationId), OrderByType.Asc, nameof(PayChannel), OrderByType.Asc, nameof(ReportKey), OrderByType.Asc, true)]
[SugarIndex("idx_game_order_apple_original_transaction_id", nameof(AppleOriginalTransactionId), OrderByType.Asc)]
// 首页聚合「今日订单」按 CreatedTime 过滤计数走索引
[SugarIndex("idx_game_order_created_time", nameof(CreatedTime), OrderByType.Asc)]
[SugarIndex("ux_game_purchase_order_qualification", nameof(QualificationKey), OrderByType.Asc, true)]
[SugarIndex("ux_game_purchase_order_public_id", nameof(ApplicationId), OrderByType.Asc, nameof(OrderId), OrderByType.Asc, true)]
[SugarIndex("ux_game_order_fulfillment_key", nameof(ApplicationId), OrderByType.Asc, nameof(FulfillmentKey), OrderByType.Asc, true)]
[SugarIndex("idx_game_purchase_order_pending", nameof(ApplicationId), OrderByType.Asc, nameof(Environment), OrderByType.Asc, nameof(AccountId), OrderByType.Asc, nameof(PlayerId), OrderByType.Asc, nameof(AreaId), OrderByType.Asc, nameof(CreatedTime), OrderByType.Asc)]
[BusinessTable]
[IncrementTable]
public class GameOrderEntity : EntityBasic
{
    /// <summary>订单所属应用，区服和履约记录须属于同一应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    /// <summary>不可变支付配置版本主键。</summary>
    public long? PaymentConfigVersionId { get; set; }

    /// <summary>建单时固定的可支付截止时间（Unix 秒）。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long ExpiresAt { get; set; }

    /// <summary>签名请求中的来源分包。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long SourcePackageId { get; set; }

    /// <summary>实际提供支付配置的分包，继承时为母包。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long EffectivePackageId { get; set; }


    /// <summary>
    /// 订单状态
    /// </summary>
    [SugarColumn(ColumnDescription = "订单状态", DefaultValue = "0")]
    public OrderStatusEnum Status { get; set; }

    /// <summary>
    /// 角色ID
    /// </summary>
    [SugarColumn(ColumnDescription = "玩家ID")]
    public string PlayerId { get; set; } = null!;

    /// <summary>
    /// 金钱数量
    /// </summary>
    [SugarColumn(ColumnDescription = "金钱数量", DefaultValue = "0")]
    public uint Amount { get; set; }

    /// <summary>
    /// 内容
    /// </summary>
    [SugarColumn(ColumnDescription = "内容", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string Content { get; set; } = null!;

    /// <summary>
    /// 区服Id
    /// </summary>
    [SugarColumn(ColumnDescription = "区服ID", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 第三方订单id
    /// </summary>
    [SugarColumn(ColumnDescription = "第三方订单id", IsNullable = true)]
    public string OrderId { get; set; } = null!;

    private string? _reportKey;

    /// <summary>可信支付流水上报所占用的外部订单号。未上报订单为空。</summary>
    [SugarColumn(ColumnDescription = "上报流水键", IsNullable = true)]
    public string? ReportKey { get => _reportKey; set => _reportKey = string.IsNullOrWhiteSpace(value) ? null : value; }

    /// <summary>
    /// 商品Id
    /// </summary>
    [SugarColumn(ColumnDescription = "商品", DefaultValue = "0")]
    public long Sku { get; set; }

    /// <summary>
    /// 渠道商品 ID。旧 GameUserPay 协议使用字符串商品号；常规订单继续使用 <see cref="Sku"/> 数值商品 ID。
    /// </summary>
    [SugarColumn(ColumnDescription = "渠道商品ID", Length = EntityStringLength.Length256, IsNullable = true)]
    public string ProductId { get; set; } = null!;

    /// <summary>
    /// 支付渠道,由客户端传入
    /// </summary>
    [SugarColumn(ColumnDescription = "支付渠道")]
    public string PayChannel { get; set; } = null!;

    /// <summary>
    /// 客户端所属渠道
    /// </summary>
    [SugarColumn(ColumnDescription = "客户端所属渠道")]
    public string Channel { get; set; } = null!;

    /// <summary>
    /// 客户端子渠道
    /// </summary>
    [SugarColumn(ColumnDescription = "客户端所属子渠道", IsNullable = true)]
    public string SubChannel { get; set; } = null!;

    /// <summary>
    /// 全局平台
    /// </summary>
    [SugarColumn(ColumnDescription = "全局平台")]
    public string Platform { get; set; } = null!;

    /// <summary>
    /// 国家/地区代码
    /// </summary>
    [SugarColumn(ColumnDescription = "国家/地区代码", Length = EntityStringLength.Length256, IsNullable = true)]
    public string Country { get; set; } = null!;

    /// <summary>
    /// 全局平台
    /// </summary>
    [SugarColumn(ColumnDescription = "是否为沙盒")]
    public bool? IsSandbox { get; set; }

    /// <summary>
    /// 所处的关卡
    /// </summary>
    [SugarColumn(ColumnDescription = "所处的关卡")]
    public string AdventureSuffix { get; set; } = null!;

    /// <summary>
    /// 所属账号
    /// </summary>
    [SugarColumn(ColumnDescription = "所属账号")]
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 角色注册时间
    /// </summary>
    [SugarColumn(ColumnDescription = "角色注册时间")]
    public long? RoleRegisterTime { get; set; }

    /// <summary>
    /// Apple 交易ID
    /// </summary>
    [SugarColumn(ColumnDescription = "Apple交易ID", IsNullable = true)]
    public string AppleTransactionId { get; set; } = null!;

    /// <summary>
    /// Apple 原始交易ID
    /// </summary>
    [SugarColumn(ColumnDescription = "Apple原始交易ID", IsNullable = true)]
    public string AppleOriginalTransactionId { get; set; } = null!;

    /// <summary>
    /// Apple 收据环境
    /// </summary>
    [SugarColumn(ColumnDescription = "Apple收据环境", IsNullable = true)]
    public string AppleReceiptEnvironment { get; set; } = null!;

    /// <summary>
    /// Apple 验证时间
    /// </summary>
    [SugarColumn(ColumnDescription = "Apple验证时间", IsNullable = true)]
    public long? AppleVerifiedTime { get; set; }

    /// <summary>
    /// 第三方支付交易号（幂等去重）。AliPay=trade_no / Xsolla=order.id / Google=OrderId；Apple 复用 AppleTransactionId。
    /// 按应用、支付渠道、环境、商户域和交易号联合唯一，数据库层面防重复处理。
    /// </summary>
    [SugarColumn(ColumnDescription = "第三方支付交易号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 验真结果留档（渠道验真输出 JSON；未验真为 NULL）
    /// </summary>
    [SugarColumn(ColumnDescription = "验真结果留档", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
    public string ReceiptJson { get; set; } = null!;

    /// <summary>
    /// 实付金额（分；GameUserPay Report 侧回填）
    /// </summary>
    [SugarColumn(ColumnDescription = "实付金额(分)", IsNullable = true)]
    public long? RealMoney { get; set; }

    /// <summary>
    /// 币种（GameUserPay Report 侧回填）
    /// </summary>
    [SugarColumn(ColumnDescription = "币种", Length = EntityStringLength.Length256, IsNullable = true)]
    public string Currency { get; set; } = null!;

    /// <summary>
    /// 下单时玩家关卡（GameUserPay Report 侧回填）
    /// </summary>
    [SugarColumn(ColumnDescription = "下单时玩家关卡", IsNullable = true)]
    public int? Level { get; set; }

    /// <summary>
    /// 支付场景（GameUserPay Report 侧回填）
    /// </summary>
    [SugarColumn(ColumnDescription = "支付场景", Length = EntityStringLength.Length256, IsNullable = true)]
    public string StrScene { get; set; } = null!;

    // 直连购买的冻结快照和履约信息。普通渠道的 PaymentState 为空，交易域使用空字符串。
    [SugarColumn(ColumnDescription = "购买资格占位", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? QualificationKey { get; set; }

    public long? ChannelConfigRevision { get; set; }

    [SugarColumn(ColumnDescription = "交易环境", DefaultValue = "", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = string.Empty;

    [SugarColumn(ColumnDescription = "协议版本", DefaultValue = "0")]
    public int ProtocolVersion { get; set; }

    [SugarColumn(IsNullable = true, ColumnDescription = "目录版本", Length = EntityStringLength.Length256)]
    public string CatalogVersion { get; set; } = null!;

    [SugarColumn(IsNullable = true, ColumnDescription = "报价键", Length = EntityStringLength.Length256)]
    public string OfferKey { get; set; } = null!;

    [SugarColumn(IsNullable = true, ColumnDescription = "商品类型", Length = EntityStringLength.Length256)]
    public string ProductType { get; set; } = null!;

    [SugarColumn(ColumnDescription = "期次", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? SeasonId { get; set; }

    [SugarColumn(IsNullable = true)]
    public long? SeasonStartAt { get; set; }

    [SugarColumn(IsNullable = true)]
    public long? SeasonEndAt { get; set; }

    [SugarColumn(IsNullable = true)]
    public long? PaymentObservedAt { get; set; }

    [SugarColumn(ColumnDescription = "选择项", Length = EntityStringLength.Length1024, IsNullable = true)]
    public string? SelectionJson { get; set; }

    [SugarColumn(ColumnDescription = "互斥组", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ExclusivityGroup { get; set; }

    [SugarColumn(IsNullable = true, ColumnDescription = "发放摘要", Length = EntityStringLength.Length256)]
    public string GrantDigest { get; set; } = null!;

    [SugarColumn(Length = EntityStringLength.Length256, DefaultValue = "")]
    public string MerchantScope { get; set; } = string.Empty;

    [SugarColumn(ColumnDescription = "渠道付款人摘要", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ChannelPayerDigest { get; set; }

    [SugarColumn(ColumnDescription = "渠道核对时间", IsNullable = true)]
    public long? LastChannelQueryAt { get; set; }

    [SugarColumn(ColumnDescription = "渠道核对分类", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ChannelQueryObservation { get; set; }

    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256)]
    public string? ObservedChannelTransactionId { get; set; }

    [SugarColumn(IsNullable = true)]
    public long? ObservedChannelPaidAt { get; set; }

    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256)] public string? PaymentReviewOwner { get; set; }

    [SugarColumn(IsNullable = true)]
    public long? PaymentReviewDueAt { get; set; }

    [SugarColumn(IsNullable = true, ColumnDescription = "支付状态", Length = EntityStringLength.Length256)]
    public string PaymentState { get; set; } = null!;

    [SugarColumn(IsNullable = true, ColumnDescription = "履约状态", Length = EntityStringLength.Length256)]
    public string DeliveryState { get; set; } = null!;

    [SugarColumn(IsNullable = true, ColumnDescription = "退款状态", Length = EntityStringLength.Length256)]
    public string RefundState { get; set; } = null!;

    [SugarColumn(ColumnDescription = "支付确认时间", IsNullable = true)]
    public long? PaidAt { get; set; }

    [SugarColumn(ColumnDescription = "待发意图键", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? FulfillmentKey { get; set; }

    [SugarColumn(ColumnDescription = "回执编号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ReceiptId { get; set; }

    [SugarColumn(ColumnDescription = "权益版本", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? EntitlementRevision { get; set; }
}
