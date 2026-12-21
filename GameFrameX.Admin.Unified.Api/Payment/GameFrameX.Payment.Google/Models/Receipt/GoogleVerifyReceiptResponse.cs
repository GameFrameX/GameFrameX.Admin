// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;
using Google.Apis.AndroidPublisher.v3.Data;

namespace GameFrameX.Payment.Google.Models.Receipt;

/// <summary>
/// Google Play 支付收据验证结果。
/// 继承 <see cref="ProductPurchase"/> 以复用 Google API 返回的所有字段，
/// 同时实现 <see cref="IPaymentVerifyReceiptResponse"/> 接口以适配统一支付抽象。
/// </summary>
/// <remarks>
/// The result of verifying a Google Play payment receipt.
/// It inherits <see cref="ProductPurchase"/> to reuse every field returned by the Google API and implements <see cref="IPaymentVerifyReceiptResponse"/> to fit the unified payment abstraction.
/// </remarks>
public class GoogleVerifyReceiptResponse : ProductPurchase, IPaymentVerifyReceiptResponse
{
    /// <summary>
    /// 是否验证成功。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the verification succeeded.
    /// </remarks>
    /// <value>是否验证成功 / Whether the verification succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 商品 SKU，取 Google 返回的产品 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product SKU, which is the product ID returned by Google.
    /// </remarks>
    /// <value>商品 SKU / Product SKU</value>
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// 角色 ID，取交易数据里的用户 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID, which is the user ID from the transaction data.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 商户订单号，取订单实体的订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant order number, which is the order number of the order entity.
    /// </remarks>
    /// <value>商户订单号 / Merchant order number</value>
    public string MerchantOrderId { get; set; } = string.Empty;

    /// <summary>
    /// 账号 ID，取订单实体的账号 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID, which is the account ID of the order entity.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 支付金额（货币单位），由订单实体的最小货币单位金额除以 100 得到。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment amount in currency units, derived from the minor currency unit amount of the order entity divided by 100.
    /// </remarks>
    /// <value>支付金额 / Payment amount</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 币种代码，取订单实体的国家/地区字段。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code, which is the country field of the order entity.
    /// </remarks>
    /// <value>币种代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 订单状态，为购买状态数值的字符串形式；购买状态缺失时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order status as the string form of the purchase state value; an empty string when the purchase state is missing.
    /// </remarks>
    /// <value>订单状态 / Order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 幂等键：优先用 Google 订单号，订单号缺失时用购买令牌。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key: the Google order number when present, otherwise the purchase token.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道交易号，读写都作用于 <see cref="OrderId"/>；订单号为 null 时读取得到空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment channel transaction identifier, which reads and writes <see cref="OrderId"/>; reading returns an empty string when the order number is null.
    /// </remarks>
    /// <value>支付渠道交易号 / Payment channel transaction identifier</value>
    public string ChannelTransactionId
    {
        get { return OrderId ?? string.Empty; }
        set { OrderId = value; }
    }

    /// <summary>
    /// 购买时间（UTC），由购买时间毫秒数换算得到；毫秒数缺失时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets the purchase time (UTC), converted from the purchase time in milliseconds; <see cref="DateTime.MinValue"/> when the milliseconds are missing.
    /// </remarks>
    /// <value>购买时间 / Purchase time</value>
    public DateTime PurchaseTime
    {
        get { return PurchaseTimeMillis.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(PurchaseTimeMillis.Value).DateTime : default; }
    }

    /// <summary>
    /// 是否为沙盒环境。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether this is the sandbox environment.
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> for the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 应用包名，即购买查询时使用的应用包名。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application package name used by the purchase look-up.
    /// </remarks>
    /// <value>应用包名 / Application package name</value>
    public string PackageName { get; set; } = string.Empty;
}