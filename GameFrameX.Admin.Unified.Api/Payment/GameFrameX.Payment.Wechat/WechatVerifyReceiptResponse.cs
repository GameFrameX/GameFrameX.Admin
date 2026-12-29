// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Wechat;

/// <summary>
/// 微信支付验证结果：承载一次验票得出的订单、交易与金额信息。
/// </summary>
/// <remarks>
/// WeChat Pay verification result: carries the order, transaction and amount information concluded from one receipt verification.
/// </remarks>
public class WechatVerifyReceiptResponse : IPaymentVerifyReceiptResponse
{
    /// <summary>
    /// 获取或设置是否验证成功。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the verification succeeded.
    /// </remarks>
    /// <value>是否验证成功 / Whether the verification succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 获取或设置商品编号（业务唯一编号）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier).
    /// </remarks>
    /// <value>商品编号 / Product id</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置角色 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置订单 ID，即商户订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID, which is the merchant order number.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置渠道交易号；此处即微信支付订单号，微信未返回时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel transaction ID; here it is the WeChat Pay transaction ID, or an empty string when WeChat returns none.
    /// </remarks>
    /// <value>渠道交易号 / Channel transaction ID</value>
    public string ChannelTransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置商户订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant order number.
    /// </remarks>
    /// <value>商户订单号 / Merchant order number</value>
    public string MerchantOrderId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置账号 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置支付金额，单位：元（微信返回的分金额换算而来，微信未返回金额时为 0）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment amount in yuan (converted from the amount in cents returned by WeChat; 0 when WeChat returns no amount).
    /// </remarks>
    /// <value>支付金额（元） / Payment amount in yuan</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 获取或设置币种代码，取自订单实体的国家或地区字段。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code, taken from the country field of the order entity.
    /// </remarks>
    /// <value>币种代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置是否沙盒环境，沿用订单实体的标记。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether this is the sandbox environment, following the flag of the order entity.
    /// </remarks>
    /// <value>是否沙盒环境 / Whether this is the sandbox environment</value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 获取或设置渠道侧订单状态，即微信查单返回的 trade_state，如 SUCCESS / NOTPAY / CLOSED。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel-side order status, which is the trade_state returned by the WeChat Pay order query, such as SUCCESS, NOTPAY or CLOSED.
    /// </remarks>
    /// <value>渠道侧订单状态 / Channel-side order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置幂等键：微信支付订单号优先，缺失时回退为商户订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key: the WeChat Pay transaction ID when present, otherwise the merchant order number.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置微信支付订单号；微信未返回时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the WeChat Pay transaction ID, or an empty string when WeChat returns none.
    /// </remarks>
    /// <value>微信支付订单号 / WeChat Pay transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;
}
