// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 直连订单给支付渠道看的视图：只含签发支付载荷与绑定订单所需的字段，由宿主从持久化订单映射得到。
/// 渠道程序集只认这份视图，不引用实体层，也不接触数据库。
/// </summary>
/// <remarks>
/// Channel-facing view of a player-direct purchase order. It carries only the fields needed to issue a payment payload and to bind the order,
/// and the host maps it from the persisted order so channel assemblies never reference the entity layer or touch the database.
/// </remarks>
public sealed class PurchasePaymentOrder
{
    /// <summary>
    /// 订单主键；绑定订单时宿主用它定位要更新的订单行。
    /// </summary>
    /// <remarks>
    /// Order primary key; the host uses it to locate the order row when binding.
    /// </remarks>
    /// <value>订单主键 / Order primary key</value>
    public long Id { get; init; }

    /// <summary>
    /// 订单所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the order.
    /// </remarks>
    /// <value>所属应用 ID / Owning application ID</value>
    public long ApplicationId { get; init; }

    /// <summary>签名请求与登录会话共同核验的来源分包。</summary>
    public long SourcePackageId { get; init; }
    public long EffectivePackageId { get; init; }
    public long? PaymentConfigVersionId { get; init; }

    /// <summary>
    /// 下单时的服务端交易环境（release 或 sandbox）。
    /// </summary>
    /// <remarks>
    /// Server trade environment at creation time (release or sandbox).
    /// </remarks>
    /// <value>服务端交易环境 / Server trade environment</value>
    public string Environment { get; init; } = string.Empty;

    /// <summary>
    /// 下单玩家账号的十进制字符串，取自认证上下文。
    /// </summary>
    /// <remarks>
    /// Decimal string of the purchasing account, taken from the authenticated context at creation time.
    /// </remarks>
    /// <value>下单账号 ID / Purchasing account ID</value>
    public string AccountId { get; init; } = string.Empty;

    /// <summary>
    /// ISO 4217 三字母币种。
    /// </summary>
    /// <remarks>
    /// ISO 4217 three-letter currency code.
    /// </remarks>
    /// <value>ISO 4217 币种 / ISO 4217 currency code</value>
    public string Currency { get; init; } = string.Empty;

    /// <summary>
    /// 目录商品编号。
    /// </summary>
    /// <remarks>
    /// Catalog product identifier.
    /// </remarks>
    /// <value>目录商品编号 / Catalog product ID</value>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// 对外公开且稳定的单号；写入支付载荷作为渠道商户单号。
    /// </summary>
    /// <remarks>
    /// Public and stable order identifier, written into the payment payload as the channel merchant order number.
    /// </remarks>
    /// <value>对外公开单号 / Public order number</value>
    public string PublicOrderId { get; init; } = string.Empty;

    /// <summary>
    /// 权威金额，整数最小货币单位（人民币为分）。
    /// </summary>
    /// <remarks>
    /// Authoritative amount in integer minor currency units (fen for CNY).
    /// </remarks>
    /// <value>最小货币单位金额 / Amount in minor currency units</value>
    public long AmountMinor { get; init; }
}
