using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单：一次购买意图的权威记录。保存不可变的商品快照、公开单号与内部订单行的映射、独立的支付/履约/退款三态。
/// </summary>
/// <remarks>
/// Player-direct purchase order: the authoritative record of one purchase intent. It keeps the immutable item snapshot, the mapping between the
/// public order identifier and the internal order row, and the independent payment, delivery and refund states.
/// </remarks>
[SugarTable(null, "玩家直连订单")]
[BusinessTable]
// 一次购买意图只允许一单：同应用、同账号、同客户端请求键唯一。
[SugarIndex("ux_game_purchase_order_qualification", nameof(QualificationKey), OrderByType.Asc, true)]
[SugarIndex("ux_game_purchase_order_request", nameof(ApplicationId), OrderByType.Asc, nameof(AccountId), OrderByType.Asc, nameof(ClientRequestId), OrderByType.Asc, true)]
// 公开单号在应用内唯一，渠道通知与玩家查询都以它定位。
[SugarIndex("ux_game_purchase_order_public_id", nameof(ApplicationId), OrderByType.Asc, nameof(PublicOrderId), OrderByType.Asc, true)]
// 与既有订单表一对一映射，保证运营视图与渠道账本复用。
[SugarIndex("ux_game_purchase_order_game_order", nameof(ApplicationId), OrderByType.Asc, nameof(GameOrderId), OrderByType.Asc, true)]
// 同一应用内渠道交易号只允许绑定一单，防同一笔交易重复入账。
[SugarIndex("ux_game_purchase_order_provider_transaction", nameof(ApplicationId), OrderByType.Asc, nameof(Environment), OrderByType.Asc, nameof(Channel), OrderByType.Asc, nameof(MerchantScope), OrderByType.Asc, nameof(ProviderTransactionId), OrderByType.Asc, true)]
// 待发意图键唯一：同单只产生一条可追踪的原意。
[SugarIndex("ux_game_purchase_order_fulfillment_key", nameof(ApplicationId), OrderByType.Asc, nameof(FulfillmentKey), OrderByType.Asc, true)]
// 在途分页按本人当前应用、环境、角色、区过滤并按创建时间倒序。
[SugarIndex("idx_game_purchase_order_pending", nameof(ApplicationId), OrderByType.Asc, nameof(Environment), OrderByType.Asc, nameof(AccountId), OrderByType.Asc, nameof(PlayerId), OrderByType.Asc, nameof(AreaId), OrderByType.Asc, nameof(CreatedTime), OrderByType.Desc)]
public sealed class GamePurchaseOrderEntity : EntityBasic
{
    /// <summary>按应用、环境、账号、角色、区、期次及互斥组占用的唯一资格；可重复商品为空。</summary>
    [SugarColumn(ColumnDescription = "购买资格占位", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? QualificationKey { get; set; }

    /// <summary>
    /// 订单所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the order.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>不可变支付配置版本主键。</summary>
    public long? PaymentConfigVersionId { get; set; }

    /// <summary>小游戏条目修订索引与不可变凭据共用主键，不受业务版本序号或环境切换影响。</summary>
    public long? ChannelConfigRevision { get; set; }

    /// <summary>实际提供支付配置的分包，继承时为母包。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long EffectivePackageId { get; set; }

    /// <summary>签名请求与登录会话共同核验的来源分包。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long SourcePackageId { get; set; }

    /// <summary>
    /// 下单时的服务端交易环境（release 或 sandbox）。
    /// </summary>
    /// <remarks>
    /// Server trade environment at creation time (release or sandbox).
    /// </remarks>
    [SugarColumn(ColumnDescription = "交易环境", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = null!;

    /// <summary>
    /// 下单玩家账号的十进制字符串，取自认证上下文。
    /// </summary>
    /// <remarks>
    /// Decimal string of the purchasing account, taken from the authenticated context.
    /// </remarks>
    [SugarColumn(ColumnDescription = "所属账号", Length = EntityStringLength.Length256)]
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 下单角色的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the purchasing role.
    /// </remarks>
    [SugarColumn(ColumnDescription = "玩家ID", Length = EntityStringLength.Length256)]
    public string PlayerId { get; set; } = null!;

    /// <summary>
    /// 下单区服。
    /// </summary>
    /// <remarks>
    /// Area of the order.
    /// </remarks>
    [SugarColumn(ColumnDescription = "区服Id", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 对外公开且稳定的单号；与内部主键、渠道商户单号、渠道交易号分别保存，不互相替代。
    /// </summary>
    /// <remarks>
    /// Public and stable order identifier. Stored separately from the internal primary key, the channel merchant order number
    /// and the channel transaction identifier; none of them substitutes another.
    /// </remarks>
    [SugarColumn(ColumnDescription = "公开单号", Length = EntityStringLength.Length256)]
    public string PublicOrderId { get; set; } = null!;

    /// <summary>
    /// 一次购买意图的随机 UUID，由客户端在首次请求前生成并持久保存。
    /// </summary>
    /// <remarks>
    /// Random UUID of one purchase intent, generated and persisted by the client before its first request.
    /// </remarks>
    [SugarColumn(ColumnDescription = "客户端请求键", Length = EntityStringLength.Length256)]
    public string ClientRequestId { get; set; } = null!;

    /// <summary>
    /// 规范化业务输入的 SHA-256 十六进制摘要；同键同意图逐字相等，否则判定为意图冲突。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the normalized business input; equal intents share it verbatim, otherwise an intent conflict is detected.
    /// </remarks>
    [SugarColumn(ColumnDescription = "意图摘要", Length = EntityStringLength.Length256)]
    public string IntentDigest { get; set; } = null!;

    /// <summary>
    /// 建单使用的契约协议版本。
    /// </summary>
    /// <remarks>
    /// Contract protocol version used to create the order.
    /// </remarks>
    [SugarColumn(ColumnDescription = "协议版本", DefaultValue = "1")]
    public int ProtocolVersion { get; set; } = 1;

    /// <summary>
    /// 建单时生效的目录版本。
    /// </summary>
    /// <remarks>
    /// Catalog version effective at creation time.
    /// </remarks>
    [SugarColumn(ColumnDescription = "目录版本", Length = EntityStringLength.Length256)]
    public string CatalogVersion { get; set; } = null!;

    /// <summary>
    /// 目录商品编号。
    /// </summary>
    /// <remarks>
    /// Catalog product identifier.
    /// </remarks>
    [SugarColumn(ColumnDescription = "商品编号", Length = EntityStringLength.Length256)]
    public string ProductId { get; set; } = null!;

    /// <summary>
    /// 消歧后的报价键。
    /// </summary>
    /// <remarks>
    /// Disambiguated offer key.
    /// </remarks>
    [SugarColumn(ColumnDescription = "报价键", Length = EntityStringLength.Length256)]
    public string OfferKey { get; set; } = null!;

    /// <summary>
    /// 商品类型，决定游戏服使用哪个发放解释器。
    /// </summary>
    /// <remarks>
    /// Product type deciding which grant interpreter the game server uses.
    /// </remarks>
    [SugarColumn(ColumnDescription = "商品类型", Length = EntityStringLength.Length256)]
    public string ProductType { get; set; } = null!;

    /// <summary>
    /// 冻结的期次；不分期商品为空。
    /// </summary>
    /// <remarks>
    /// Frozen season identifier; null for non-seasonal items.
    /// </remarks>
    [SugarColumn(ColumnDescription = "期次", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? SeasonId { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? SeasonStartAt { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? SeasonEndAt { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? PaymentObservedAt { get; set; }


    /// <summary>
    /// 规范化后的选择项 JSON（键按序排列）；没有选择项为空。
    /// </summary>
    /// <remarks>
    /// Canonical selection JSON with ordered keys; null when the item has no selection.
    /// </remarks>
    [SugarColumn(ColumnDescription = "选择项", Length = EntityStringLength.Length1024, IsNullable = true)]
    public string? SelectionJson { get; set; }

    /// <summary>
    /// 在途占位的互斥组（例如同一期的高档战令）；为空表示不做占位。
    /// </summary>
    /// <remarks>
    /// Exclusivity group used for the in-flight placeholder (for example premium battle pass of one season); null means no placeholder.
    /// </remarks>
    [SugarColumn(ColumnDescription = "互斥组", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ExclusivityGroup { get; set; }

    /// <summary>
    /// 建单时冻结的不可变发放规格 JSON，游戏服按它复算权益，不接受客户端自带的物品列表。
    /// </summary>
    /// <remarks>
    /// Immutable grant specification JSON frozen at creation time; the game server recomputes entitlements from it and never accepts
    /// a client-supplied item list.
    /// </remarks>
    [SugarColumn(ColumnDescription = "发放规格", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string GrantSpecJson { get; set; } = null!;

    /// <summary>
    /// 发放规格的 SHA-256 十六进制摘要，随通知发送并由游戏服等值核对。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the grant specification, sent with the notification and compared by the game server.
    /// </remarks>
    [SugarColumn(ColumnDescription = "发放摘要", Length = EntityStringLength.Length256)]
    public string GrantDigest { get; set; } = null!;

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
    /// 权威金额，整数最小货币单位（人民币为分）。
    /// </summary>
    /// <remarks>
    /// Authoritative amount in integer minor currency units (fen for CNY).
    /// </remarks>
    [SugarColumn(ColumnDescription = "金额(分)", DefaultValue = "0")]
    public long AmountMinor { get; set; }

    /// <summary>
    /// ISO 4217 三字母币种。
    /// </summary>
    /// <remarks>
    /// ISO 4217 three-letter currency code.
    /// </remarks>
    [SugarColumn(ColumnDescription = "币种", Length = EntityStringLength.Length256)]
    public string Currency { get; set; } = null!;

    /// <summary>
    /// 既有订单表的内部主键，一对一映射，供运营视图与渠道账本复用。
    /// </summary>
    /// <remarks>
    /// Internal primary key of the linked row in the existing order table; a one-to-one mapping reused by the operations view and the channel ledger.
    /// </remarks>
    [SugarColumn(ColumnDescription = "内部订单Id", DefaultValue = "0")]
    public long GameOrderId { get; set; }

    /// <summary>
    /// 提交给渠道的商户单号；为空表示尚未向渠道创建。
    /// </summary>
    /// <remarks>
    /// Merchant order number submitted to the channel; null when no channel order has been created yet.
    /// </remarks>
    [SugarColumn(ColumnDescription = "渠道商户单号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ChannelOutTradeNo { get; set; }

    /// <summary>首次签发支付载荷时冻结的渠道付款人摘要。</summary>
    [SugarColumn(ColumnDescription = "渠道付款人摘要", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ChannelPayerDigest { get; set; }

    /// <summary>最近一次向渠道发起缺失通知核对的 UTC 秒数，作为多实例限频标记。</summary>
    [SugarColumn(ColumnDescription = "渠道核对时间", IsNullable = true)]
    public long? LastChannelQueryAt { get; set; }

    /// <summary>查询证据分类，独立于正式入账、发货和回执，可供受限运营对账。</summary>
    [SugarColumn(ColumnDescription = "渠道核对分类", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ChannelQueryObservation { get; set; }
    /// <summary>已核对原单、签发商户、付款人和商品的渠道查询凭据。</summary>
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256)]
    public string? ObservedChannelTransactionId { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? ObservedChannelPaidAt { get; set; }
    [SugarColumn(IsNullable = true, Length = EntityStringLength.Length256)] public string? PaymentReviewOwner { get; set; }
    [SugarColumn(IsNullable = true)]
    public long? PaymentReviewDueAt { get; set; }


    /// <summary>
    /// 渠道交易号，确认付款后回填。
    /// </summary>
    /// <remarks>
    /// Channel transaction identifier, filled after payment confirmation.
    /// </remarks>
    [SugarColumn(ColumnDescription = "渠道交易号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ProviderTransactionId { get; set; }

    /// <summary>
    /// 支付状态（见 <see cref="PurchaseOrderPaymentState"/>）。
    /// </summary>
    /// <remarks>
    /// Payment state (see <see cref="PurchaseOrderPaymentState"/>).
    /// </remarks>
    [SugarColumn(ColumnDescription = "支付状态", Length = EntityStringLength.Length256)]
    public string PaymentState { get; set; } = null!;

    /// <summary>
    /// 履约状态（见 <see cref="PurchaseOrderDeliveryState"/>）。
    /// </summary>
    /// <remarks>
    /// Delivery state (see <see cref="PurchaseOrderDeliveryState"/>).
    /// </remarks>
    [SugarColumn(ColumnDescription = "履约状态", Length = EntityStringLength.Length256)]
    public string DeliveryState { get; set; } = null!;

    /// <summary>
    /// 退款状态（见 <see cref="PurchaseOrderRefundState"/>）。
    /// </summary>
    /// <remarks>
    /// Refund state (see <see cref="PurchaseOrderRefundState"/>).
    /// </remarks>
    [SugarColumn(ColumnDescription = "退款状态", Length = EntityStringLength.Length256)]
    public string RefundState { get; set; } = null!;

    /// <summary>
    /// 可支付截止时间（UTC Unix 秒）；超过后建单回放不再返回支付载荷。
    /// </summary>
    /// <remarks>
    /// Payable deadline (UTC Unix seconds); create replays no longer return a payment payload after it.
    /// </remarks>
    [SugarColumn(ColumnDescription = "可支付截止", DefaultValue = "0")]
    public long ExpiresAt { get; set; }

    /// <summary>
    /// 支付确认时间（UTC Unix 秒）；未确认付款为空。
    /// </summary>
    /// <remarks>
    /// Payment confirmation time (UTC Unix seconds); null when unpaid.
    /// </remarks>
    [SugarColumn(ColumnDescription = "支付确认时间", IsNullable = true)]
    public long? PaidAt { get; set; }

    /// <summary>
    /// 待发意图键；支付确认时生成并保持不变，重试与核对都以它为唯一依据。
    /// </summary>
    /// <remarks>
    /// Delivery intent key generated on payment confirmation and never changed; retries and verification use it as the single basis.
    /// </remarks>
    [SugarColumn(ColumnDescription = "待发意图键", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? FulfillmentKey { get; set; }

    /// <summary>
    /// 游戏服持久回执编号；只有追溯到匹配回执才填写。
    /// </summary>
    /// <remarks>
    /// Persistent game-server receipt identifier; only filled when a matching receipt is traceable.
    /// </remarks>
    [SugarColumn(ColumnDescription = "回执编号", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? ReceiptId { get; set; }

    /// <summary>
    /// 游戏服回执携带的权益版本；客户端以它向游戏服读取权威权益。
    /// </summary>
    /// <remarks>
    /// Entitlement revision carried by the game-server receipt; the client reads authoritative entitlements from the game server by it.
    /// </remarks>
    [SugarColumn(ColumnDescription = "权益版本", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? EntitlementRevision { get; set; }

    /// <summary>
    /// 回执原文留档（脱敏后的 JSON）；没有回执为空。
    /// </summary>
    /// <remarks>
    /// Archived receipt JSON (redacted); null without a receipt.
    /// </remarks>
    [SugarColumn(ColumnDescription = "回执留档", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
    public string? ReceiptJson { get; set; }
}
