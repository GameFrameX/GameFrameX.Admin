// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.Models.Verification;

/// <summary>
/// Apple verifyReceipt 响应中的一条应用内购买交易记录。字段均为 Apple 返回的原始字符串，未做类型转换。
/// </summary>
/// <remarks>
/// One in-app purchase transaction record in an Apple verifyReceipt response. Every field is the raw string returned by Apple and is not converted.
/// </remarks>
public class AppleVerificationTransactionInfo
{
    /// <summary>
    /// 获取或设置 Apple 交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple transaction ID.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;
    /// <summary>
    /// 获取或设置原始交易号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original transaction ID.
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
    /// 获取或设置购买日期，Apple 格式的日期字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase date as an Apple-formatted date string.
    /// </remarks>
    /// <value>购买日期 / Purchase date</value>
    public string PurchaseDate { get; set; } = string.Empty;
    /// <summary>
    /// 获取或设置购买日期的 UNIX 毫秒时间戳字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase date as a UNIX millisecond timestamp string.
    /// </remarks>
    /// <value>购买日期（毫秒时间戳） / Purchase date in milliseconds</value>
    public string PurchaseDateMs { get; set; } = string.Empty;
    /// <summary>
    /// 获取或设置原始购买日期，Apple 格式的日期字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original purchase date as an Apple-formatted date string.
    /// </remarks>
    /// <value>原始购买日期 / Original purchase date</value>
    public string OriginalPurchaseDate { get; set; } = string.Empty;
    /// <summary>
    /// 获取或设置原始购买日期的 UNIX 毫秒时间戳字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original purchase date as a UNIX millisecond timestamp string.
    /// </remarks>
    /// <value>原始购买日期（毫秒时间戳） / Original purchase date in milliseconds</value>
    public string OriginalPurchaseDateMs { get; set; } = string.Empty;
    /// <summary>
    /// 获取或设置订阅产品的过期日期，Apple 格式的日期字符串；非订阅产品为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expiration date of a subscription product as an Apple-formatted date string; null for a non-subscription product.
    /// </remarks>
    /// <value>过期日期 / Expiration date</value>
    public string? ExpiresDate { get; set; }
    /// <summary>
    /// 获取或设置订阅产品的过期日期的 UNIX 毫秒时间戳字符串；非订阅产品为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expiration date of a subscription product as a UNIX millisecond timestamp string; null for a non-subscription product.
    /// </remarks>
    /// <value>过期日期（毫秒时间戳） / Expiration date in milliseconds</value>
    public string? ExpiresDateMs { get; set; }
    /// <summary>
    /// 获取或设置购买数量字符串，默认为 <c>1</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase quantity string; defaults to <c>1</c>.
    /// </remarks>
    /// <value>购买数量 / Purchase quantity</value>
    public string Quantity { get; set; } = "1";
    /// <summary>
    /// 获取或设置一个值，指示购买是否处于试用期，Apple 返回的原始字符串（<c>true</c> 或 <c>false</c>），默认为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the purchase is in a trial period, as the raw string returned by Apple (<c>true</c> or <c>false</c>); defaults to <c>false</c>.
    /// </remarks>
    /// <value>试用期标记字符串 / Trial period flag string</value>
    public string IsTrialPeriod { get; set; } = "false";
    /// <summary>
    /// 获取或设置一个值，指示购买是否处于介绍性优惠期，Apple 返回的原始字符串（<c>true</c> 或 <c>false</c>），默认为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the purchase is in an introductory offer period, as the raw string returned by Apple (<c>true</c> or <c>false</c>); defaults to <c>false</c>.
    /// </remarks>
    /// <value>介绍性优惠期标记字符串 / Introductory offer period flag string</value>
    public string IsInIntroOfferPeriod { get; set; } = "false";
    /// <summary>
    /// 获取或设置取消日期，Apple 格式的日期字符串；未取消时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the cancellation date as an Apple-formatted date string; null when not cancelled.
    /// </remarks>
    /// <value>取消日期 / Cancellation date</value>
    public string? CancellationDate { get; set; }
    /// <summary>
    /// 获取或设置 Apple 返回的取消原因；未取消时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the cancellation reason returned by Apple; null when not cancelled.
    /// </remarks>
    /// <value>取消原因 / Cancellation reason</value>
    public string? CancellationReason { get; set; }
    /// <summary>
    /// 获取或设置 Web 订单行项目 ID；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the web order line item ID; null when Apple returns none.
    /// </remarks>
    /// <value>Web 订单行项目 ID / Web order line item ID</value>
    public string? WebOrderLineItemId { get; set; }
    /// <summary>
    /// 获取或设置促销优惠 ID；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the promotional offer ID; null when Apple returns none.
    /// </remarks>
    /// <value>促销优惠 ID / Promotional offer ID</value>
    public string? PromotionalOfferId { get; set; }
    /// <summary>
    /// 获取或设置订阅组标识符；非订阅产品为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the subscription group identifier; null for a non-subscription product.
    /// </remarks>
    /// <value>订阅组标识符 / Subscription group identifier</value>
    public string? SubscriptionGroupIdentifier { get; set; }
}