using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.AliPay;

public class AliPayVerifyReceiptResponse : IPaymentVerifyReceiptResponse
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
    /// 获取或设置渠道交易号；此处即支付宝交易号，支付宝未返回时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel transaction ID; here it is the Alipay trade number, or an empty string when Alipay returns none.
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
    /// 获取或设置支付金额，单位：元（订单金额由分换算而来）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment amount in yuan (the order amount converted from cents).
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
    /// 获取或设置渠道侧订单状态，即支付宝查单返回的 trade_status。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel-side order status, which is the trade_status returned by the Alipay order query.
    /// </remarks>
    /// <value>渠道侧订单状态 / Channel-side order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置幂等键：支付宝交易号优先，缺失时回退为商户订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key: the Alipay trade number when present, otherwise the merchant order number.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置支付宝交易号；支付宝未返回时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Alipay trade number, or an empty string when Alipay returns none.
    /// </remarks>
    /// <value>支付宝交易号 / Alipay trade number</value>
    public string TradeNo { get; set; } = string.Empty;
}