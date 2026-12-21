using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Apple.Models.Verification;

/// <summary>
/// Apple 支付验证收据结果。收据路径与 Server API 路径都映射为此类型，金额取自订单，其余交易信息取自 Apple 的返回。
/// </summary>
/// <remarks>
/// Apple payment verify receipt result. Both the receipt path and the Server API path map to this type; the amount comes from the order and the remaining transaction information comes from Apple's response.
/// </remarks>
public class AppleVerifyReceiptResponse : IPaymentVerifyReceiptResponse
{
    /// <summary>
    /// 获取或设置一个值，指示验证是否成功。只有验证成功的结果才会携带该结果，因此成功时恒为 <c>true</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether verification succeeded. Only a successful verification produces this result, so it is always <c>true</c> on success.
    /// </remarks>
    /// <value>验证成功为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when verification succeeded; otherwise <c>false</c></value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 获取或设置商品 SKU，取 Apple 返回的产品 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product SKU, which is the product ID returned by Apple.
    /// </remarks>
    /// <value>商品 SKU / Product SKU</value>
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置角色 ID，取交易数据上报的用户 ID；客户端未上报时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID, which is the user ID reported in the transaction data; an empty string when the client reported none.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置订单 ID，取 Apple 交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID, which is the Apple transaction ID.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置支付渠道交易号，即 Apple 交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment channel transaction ID, which is the Apple transaction ID.
    /// </remarks>
    /// <value>支付渠道交易号 / Payment channel transaction ID</value>
    public string ChannelTransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置商户订单号，取订单的订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant order ID, which is the order number of the order.
    /// </remarks>
    /// <value>商户订单号 / Merchant order ID</value>
    public string MerchantOrderId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置账号 ID，取订单的账号 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID, which is taken from the order.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置支付金额，为订单金额由最小货币单位换算后的金额（订单金额除以 100）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment amount, which is the order amount converted from minor currency units (the order amount divided by 100).
    /// </remarks>
    /// <value>支付金额 / Payment amount</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 获取或设置币种代码。收据路径取订单的国家代码；Server API 路径优先取 Apple 返回的币种，缺失时取订单的国家代码。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code. The receipt path uses the order's country code; the Server API path prefers the currency returned by Apple and falls back to the order's country code when it is missing.
    /// </remarks>
    /// <value>币种代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置订单状态，验证成功时固定为 <c>PURCHASED</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order status, which is always <c>PURCHASED</c> when verification succeeds.
    /// </remarks>
    /// <value>订单状态 / Order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置幂等键，取 Apple 交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key, which is the Apple transaction ID.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Apple 交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple transaction ID.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置原始交易号（同一订阅或恢复购买共用的首个交易号）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original transaction ID (the first transaction ID shared by a subscription or a restored purchase).
    /// </remarks>
    /// <value>原始交易 ID / Original transaction ID</value>
    public string OriginalTransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Apple 产品 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple product ID.
    /// </remarks>
    /// <value>产品 ID / Product ID</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置购买日期。Apple 未提供或无法解析时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase date. <see cref="DateTime.MinValue"/> when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>购买日期 / Purchase date</value>
    public DateTime PurchaseDate { get; set; }

    /// <summary>
    /// 获取或设置购买日期的 UNIX 毫秒时间戳；Apple 未提供或无法解析时为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase date as a UNIX millisecond timestamp; 0 when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>购买日期（毫秒时间戳） / Purchase date in milliseconds</value>
    public long PurchaseDateMs { get; set; }

    /// <summary>
    /// 获取或设置原始购买日期。Apple 未提供或无法解析时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original purchase date. <see cref="DateTime.MinValue"/> when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>原始购买日期 / Original purchase date</value>
    public DateTime OriginalPurchaseDate { get; set; }

    /// <summary>
    /// 获取或设置原始购买日期的 UNIX 毫秒时间戳；Apple 未提供或无法解析时为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original purchase date as a UNIX millisecond timestamp; 0 when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>原始购买日期（毫秒时间戳） / Original purchase date in milliseconds</value>
    public long OriginalPurchaseDateMs { get; set; }

    /// <summary>
    /// 获取或设置订阅产品的过期日期；非订阅产品或 Apple 未提供时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expiration date of a subscription product; <see cref="DateTime.MinValue"/> for a non-subscription product or when Apple provides none.
    /// </remarks>
    /// <value>过期日期 / Expiration date</value>
    public DateTime ExpiresDate { get; set; }

    /// <summary>
    /// 获取或设置订阅产品的过期日期的 UNIX 毫秒时间戳；Apple 未提供时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expiration date of a subscription product as a UNIX millisecond timestamp; null when Apple provides none.
    /// </remarks>
    /// <value>过期日期（毫秒时间戳） / Expiration date in milliseconds</value>
    public long? ExpiresDateMs { get; set; }

    /// <summary>
    /// 获取或设置购买数量；Apple 未提供或无法解析时为 1。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase quantity; 1 when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>购买数量 / Purchase quantity</value>
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// 获取或设置应用 Bundle ID。收据路径取收据中的 Bundle ID，缺失时为空字符串；Server API 路径取交易中的 Bundle ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application bundle ID. The receipt path uses the bundle ID from the receipt, or an empty string when missing; the Server API path uses the bundle ID from the transaction.
    /// </remarks>
    /// <value>应用 Bundle ID / Application bundle ID</value>
    public string BundleId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置应用版本，取收据中的应用版本；收据未提供或走 Server API 路径时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application version from the receipt; an empty string when the receipt provides none or the Server API path is used.
    /// </remarks>
    /// <value>应用版本 / Application version</value>
    public string ApplicationVersion { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置一个值，指示验证是否发生在沙盒环境。收据路径在 Apple 返回沙盒或客户端声明沙盒时为 <c>true</c>；
    /// Server API 路径以 Apple 返回的交易环境为准。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether verification happened in the sandbox environment. The receipt path yields <c>true</c> when Apple returns the sandbox environment or the client declares it; the Server API path relies on the transaction environment returned by Apple.
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> in the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 获取或设置验证状态码。收据路径为 Apple verifyReceipt 的状态码（成功时为 0）；Server API 路径固定为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the verification status code. The receipt path uses the Apple verifyReceipt status code (0 on success); the Server API path always uses 0.
    /// </remarks>
    /// <value>验证状态码 / Verification status code</value>
    public int Status { get; set; }

    /// <summary>
    /// 获取或设置一个值，指示购买是否处于试用期。仅收据路径根据 Apple 返回判断；Server API 路径固定为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the purchase is in a trial period. Only the receipt path derives it from Apple's response; the Server API path always uses <c>false</c>.
    /// </remarks>
    /// <value>试用期购买为 <c>true</c>；否则为 <c>false</c> / <c>true</c> for a trial period purchase; otherwise <c>false</c></value>
    public bool IsTrialPeriod { get; set; }

    /// <summary>
    /// 获取或设置一个值，指示购买是否处于介绍性优惠期。仅收据路径根据 Apple 返回判断；Server API 路径固定为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the purchase is in an introductory offer period. Only the receipt path derives it from Apple's response; the Server API path always uses <c>false</c>.
    /// </remarks>
    /// <value>介绍性优惠期购买为 <c>true</c>；否则为 <c>false</c> / <c>true</c> for a purchase in an introductory offer period; otherwise <c>false</c></value>
    public bool IsInIntroOfferPeriod { get; set; }

    /// <summary>
    /// 获取或设置取消（撤销）日期。收据路径取交易的取消日期且只按日期字符串解析；Server API 路径取交易的撤销时间戳。Apple 未提供时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the cancellation (revocation) date. The receipt path uses the cancellation date of the purchase record and parses only the date string; the Server API path uses the revocation timestamp of the transaction. <see cref="DateTime.MinValue"/> when Apple provides none.
    /// </remarks>
    /// <value>取消日期 / Cancellation date</value>
    public DateTime CancellationDate { get; set; }

    /// <summary>
    /// 获取或设置取消原因。Apple 未提供时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the cancellation reason. An empty string when Apple provides none.
    /// </remarks>
    /// <value>取消原因 / Cancellation reason</value>
    public string CancellationReason { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Web 订单行项目 ID。Apple 未提供时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the web order line item ID. An empty string when Apple provides none.
    /// </remarks>
    /// <value>Web 订单行项目 ID / Web order line item ID</value>
    public string WebOrderLineItemId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置促销优惠 ID。Apple 未提供时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the promotional offer ID. An empty string when Apple provides none.
    /// </remarks>
    /// <value>促销优惠 ID / Promotional offer ID</value>
    public string PromotionalOfferId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置订阅组标识符。Apple 未提供时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the subscription group identifier. An empty string when Apple provides none.
    /// </remarks>
    /// <value>订阅组标识符 / Subscription group identifier</value>
    public string SubscriptionGroupIdentifier { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置验证环境（Sandbox 或 Production）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the verification environment (Sandbox or Production).
    /// </remarks>
    /// <value>环境 / Environment</value>
    public string Environment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置收据创建日期。Server API 路径取交易的签名时间；Apple 未提供或无法解析时为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the receipt creation date. The Server API path uses the signed date of the transaction; <see cref="DateTime.MinValue"/> when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>收据创建日期 / Receipt creation date</value>
    public DateTime ReceiptCreationDate { get; set; }

    /// <summary>
    /// 获取或设置收据创建日期的 UNIX 毫秒时间戳；Apple 未提供或无法解析时为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the receipt creation date as a UNIX millisecond timestamp; 0 when Apple provides none or it cannot be parsed.
    /// </remarks>
    /// <value>收据创建日期（毫秒时间戳） / Receipt creation date in milliseconds</value>
    public long ReceiptCreationDateMs { get; set; }

    /// <summary>
    /// 获取或设置 Apple 处理验证请求的日期。仅收据路径提供；Server API 路径固定为 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the date on which Apple processed the verification request. Provided only by the receipt path; the Server API path always uses <see cref="DateTime.MinValue"/>.
    /// </remarks>
    /// <value>请求日期 / Request date</value>
    public DateTime RequestDate { get; set; }

    /// <summary>
    /// 获取或设置 Apple 处理验证请求日期的 UNIX 毫秒时间戳。仅收据路径提供；Apple 未提供、无法解析或走 Server API 路径时为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the date on which Apple processed the verification request as a UNIX millisecond timestamp. Provided only by the receipt path; 0 when Apple provides none, it cannot be parsed, or the Server API path is used.
    /// </remarks>
    /// <value>请求日期（毫秒时间戳） / Request date in milliseconds</value>
    public long RequestDateMs { get; set; }
}