// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 包含交易信息的解码负载。
/// </summary>
/// <remarks>
/// A decoded payload containing transaction information.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/jwstransactiondecodedpayload</para>
/// </remarks>
public class JWSTransactionDecodedPayload : DecodedSignedData
{
    /// <summary>
    /// 购买的原始交易标识符。
    /// </summary>
    /// <remarks>
    /// The original transaction identifier of a purchase.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/originaltransactionid</para>
    /// </remarks>
    /// <value>购买的原始交易标识符 / The original transaction identifier of a purchase</value>
    public string OriginalTransactionId { get; set; } = null!;

    /// <summary>
    /// 交易的唯一标识符，例如应用内购买、恢复的应用内购买或订阅续期。
    /// </summary>
    /// <remarks>
    /// The unique identifier for a transaction such as an in-app purchase, restored in-app purchase, or subscription renewal.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/transactionid</para>
    /// </remarks>
    /// <value>交易的唯一标识符，例如应用内购买、恢复的应用内购买或订阅续期 / The unique identifier for a transaction such as an in-app purchase, restored in-app purchase, or subscription renewal</value>
    public string TransactionId { get; set; } = null!;

    /// <summary>
    /// 跨设备的订阅购买事件（包括续期）的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of subscription-purchase events across devices, including renewals.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/weborderlineitemid</para>
    /// </remarks>
    /// <value>跨设备的订阅购买事件（包括续期）的唯一标识符 / The unique identifier of subscription-purchase events across devices, including renewals</value>
    public string WebOrderLineItemId { get; set; } = null!;

    /// <summary>
    /// 应用的 Bundle ID。
    /// </summary>
    /// <remarks>
    /// The bundle identifier of an app.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/bundleid</para>
    /// </remarks>
    /// <value>应用的 Bundle ID / The bundle identifier of an app</value>
    public string BundleId { get; set; } = null!;

    /// <summary>
    /// 您在 App Store Connect 中创建的产品的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier for the product, that you create in App Store Connect.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/productid</para>
    /// </remarks>
    /// <value>您在 App Store Connect 中创建的产品的唯一标识符 / The unique identifier for the product, that you create in App Store Connect</value>
    public string ProductId { get; set; } = null!;

    /// <summary>
    /// 订阅所属的订阅组标识符。
    /// </summary>
    /// <remarks>
    /// The identifier of the subscription group that the subscription belongs to.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/subscriptiongroupidentifier</para>
    /// </remarks>
    /// <value>订阅所属的订阅组标识符 / The identifier of the subscription group that the subscription belongs to</value>
    public string SubscriptionGroupIdentifier { get; set; } = null!;

    /// <summary>
    /// App Store 对应用内购买、恢复的应用内购买、订阅或中断后的订阅续期向用户账户收费的时间。
    /// </summary>
    /// <remarks>
    /// The time that the App Store charged the user’s account for an in-app purchase, a restored in-app purchase, a subscription, or a subscription renewal after a lapse.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/purchasedate</para>
    /// </remarks>
    /// <value>App Store 对应用内购买、恢复的应用内购买、订阅或中断后的订阅续期向用户账户收费的时间 / The time that the App Store charged the user’s account for an in-app purchase, a restored in-app purchase, a subscription, or a subscription renewal after a lapse</value>
    public long? PurchaseDate { get; set; }

    /// <summary>
    /// 与原始交易标识符关联的交易的购买日期。
    /// </summary>
    /// <remarks>
    /// The purchase date of the transaction associated with the original transaction identifier.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/originalpurchasedate</para>
    /// </remarks>
    /// <value>与原始交易标识符关联的交易的购买日期 / The purchase date of the transaction associated with the original transaction identifier</value>
    public long? OriginalPurchaseDate { get; set; }

    /// <summary>
    /// 自动续期订阅过期或续期的 UNIX 时间（以毫秒为单位）。
    /// </summary>
    /// <remarks>
    /// The UNIX time, in milliseconds, an auto-renewable subscription expires or renews.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/expiresdate</para>
    /// </remarks>
    /// <value>自动续期订阅过期或续期的 UNIX 时间（以毫秒为单位） / The UNIX time, in milliseconds, an auto-renewable subscription expires or renews</value>
    public long? ExpiresDate { get; set; }

    /// <summary>
    /// 购买的消耗型产品的数量。
    /// </summary>
    /// <remarks>
    /// The number of consumable products purchased.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/quantity</para>
    /// </remarks>
    /// <value>购买的消耗型产品的数量 / The number of consumable products purchased</value>
    public int? Quantity { get; set; }

    /// <summary>
    /// 应用内购买的类型。
    /// </summary>
    /// <remarks>
    /// The type of the in-app purchase.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/type</para>
    /// </remarks>
    /// <value>应用内购买的类型 / The type of the in-app purchase</value>
    public Type? Type { get; set; }

    /// <summary>
    /// 应用可选生成的 UUID，用于将客户的应用内购买与其产生的 App Store 交易映射。
    /// </summary>
    /// <remarks>
    /// The UUID that an app optionally generates to map a customer’s in-app purchase with its resulting App Store transaction.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/appaccounttoken</para>
    /// </remarks>
    /// <value>应用可选生成的 UUID，用于将客户的应用内购买与其产生的 App Store 交易映射 / The UUID that an app optionally generates to map a customer’s in-app purchase with its resulting App Store transaction</value>
    public string AppAccountToken { get; set; } = null!;

    /// <summary>
    /// 描述交易是由用户购买还是通过家庭共享提供给他们的字符串。
    /// </summary>
    /// <remarks>
    /// A string that describes whether the transaction was purchased by the user, or is available to them through Family Sharing.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/inappownershiptype</para>
    /// </remarks>
    /// <value>描述交易是由用户购买还是通过家庭共享提供给他们的字符串 / A string that describes whether the transaction was purchased by the user, or is available to them through Family Sharing</value>
    public InAppOwnershipType? InAppOwnershipType { get; set; }

    /// <summary>
    /// App Store 退款交易或从家庭共享中撤销交易的原因。
    /// </summary>
    /// <remarks>
    /// The reason that the App Store refunded the transaction or revoked it from Family Sharing.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/revocationreason</para>
    /// </remarks>
    /// <value>App Store 退款交易或从家庭共享中撤销交易的原因 / The reason that the App Store refunded the transaction or revoked it from Family Sharing</value>
    public RevocationReason? RevocationReason { get; set; }

    /// <summary>
    /// Apple 支持退款交易的 UNIX 时间（以毫秒为单位）。
    /// </summary>
    /// <remarks>
    /// The UNIX time, in milliseconds, that Apple Support refunded a transaction.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/revocationdate</para>
    /// </remarks>
    /// <value>Apple 支持退款交易的 UNIX 时间（以毫秒为单位） / The UNIX time, in milliseconds, that Apple Support refunded a transaction</value>
    public long? RevocationDate { get; set; }

    /// <summary>
    /// 指示用户是否已升级到其他订阅的布尔值。
    /// </summary>
    /// <remarks>
    /// The Boolean value that indicates whether the user upgraded to another subscription.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/isupgraded</para>
    /// </remarks>
    /// <value>指示用户是否已升级到其他订阅的布尔值 / The Boolean value that indicates whether the user upgraded to another subscription</value>
    public bool? IsUpgraded { get; set; }

    /// <summary>
    /// 表示促销优惠类型的值。
    /// </summary>
    /// <remarks>
    /// A value that represents the promotional offer type.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/offertype</para>
    /// </remarks>
    /// <value>表示促销优惠类型的值 / A value that represents the promotional offer type</value>
    public OfferType? OfferType { get; set; }

    /// <summary>
    /// 包含优惠代码或促销优惠标识符的标识符。
    /// </summary>
    /// <remarks>
    /// The identifier that contains the offer code or the promotional offer identifier.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/offeridentifier</para>
    /// </remarks>
    /// <value>包含优惠代码或促销优惠标识符的标识符 / The identifier that contains the offer code or the promotional offer identifier</value>
    public string OfferIdentifier { get; set; } = null!;

    /// <summary>
    /// 服务器环境，沙盒或生产环境。
    /// </summary>
    /// <remarks>
    /// The server environment, either sandbox or production.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/environment</para>
    /// </remarks>
    /// <value>服务器环境，沙盒或生产环境 / The server environment, either sandbox or production</value>
    public ApplePayEnvironment? Environment { get; set; }

    /// <summary>
    /// 代表购买所关联的 App Store 店面的国家或地区的三字母代码。
    /// </summary>
    /// <remarks>
    /// The three-letter code that represents the country or region associated with the App Store storefront for the purchase.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/storefront</para>
    /// </remarks>
    /// <value>代表购买所关联的 App Store 店面的国家或地区的三字母代码 / The three-letter code that represents the country or region associated with the App Store storefront for the purchase</value>
    public string Storefront { get; set; } = null!;

    /// <summary>
    /// Apple 定义的值，用于唯一标识与购买关联的 App Store 店面。
    /// </summary>
    /// <remarks>
    /// An Apple-defined value that uniquely identifies the App Store storefront associated with the purchase.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/storefrontid</para>
    /// </remarks>
    /// <value>Apple 定义的值，用于唯一标识与购买关联的 App Store 店面 / An Apple-defined value that uniquely identifies the App Store storefront associated with the purchase</value>
    public string StorefrontId { get; set; } = null!;

    /// <summary>
    /// 购买交易的原因，指示它是客户的购买，还是系统发起的自动续期订阅的续订。
    /// </summary>
    /// <remarks>
    /// The reason for the purchase transaction, which indicates whether it’s a customer’s purchase or a renewal for an auto-renewable subscription that the system initates.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/transactionreason</para>
    /// </remarks>
    /// <value>购买交易的原因，指示它是客户的购买，还是系统发起的自动续期订阅的续订 / The reason for the purchase transaction, which indicates whether it’s a customer’s purchase or a renewal for an auto-renewable subscription that the system initates</value>
    public TransactionReason? TransactionReason { get; set; }

    /// <summary>
    /// 商品价格的三字母 ISO 4217 币种代码。
    /// </summary>
    /// <remarks>
    /// The three-letter ISO 4217 currency code for the price of the product.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/currency</para>
    /// </remarks>
    /// <value>商品价格的三字母 ISO 4217 币种代码 / The three-letter ISO 4217 currency code for the price of the product</value>
    public string Currency { get; set; } = null!;

    /// <summary>
    /// 您在 App Store Connect 中配置的应用内购买或订阅优惠的价格（以千分之一货币单位计）。
    /// </summary>
    /// <remarks>
    /// The price, in milliunits, of the in-app purchase or subscription offer that you configured in App Store Connect.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/price</para>
    /// </remarks>
    /// <value>您在 App Store Connect 中配置的应用内购买或订阅优惠的价格（以千分之一货币单位计） / The price, in milliunits, of the in-app purchase or subscription offer that you configured in App Store Connect</value>
    public long? Price { get; set; }

    /// <summary>
    /// 您为优惠配置的支付模式。
    /// </summary>
    /// <remarks>
    /// The payment mode you configure for the offer.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/offerdiscounttype</para>
    /// </remarks>
    /// <value>您为优惠配置的支付模式 / The payment mode you configure for the offer</value>
    public OfferDiscountType? OfferDiscountType { get; set; }

    /// <summary>
    /// 应用下载交易的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of the app download transaction.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/appTransactionId</para>
    /// </remarks>
    /// <value>应用下载交易的唯一标识符 / The unique identifier of the app download transaction</value>
    public string AppTransactionId { get; set; } = null!;

    /// <summary>
    /// 优惠的持续时间。
    /// </summary>
    /// <remarks>
    /// The duration of the offer.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/offerPeriod</para>
    /// </remarks>
    /// <value>优惠的持续时间 / The duration of the offer</value>
    public string OfferPeriod { get; set; } = null!;

    /// <summary>
    /// 适用于交易的退款或撤销类型。
    /// </summary>
    /// <remarks>
    /// The type of the refund or revocation that applies to the transaction.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/revocationtype</para>
    /// </remarks>
    /// <value>适用于交易的退款或撤销类型 / The type of the refund or revocation that applies to the transaction</value>
    public RevocationType? RevocationType { get; set; }

    /// <summary>
    /// App Store 已退款或撤销的交易金额所占的百分比（以千分比为单位）。
    /// </summary>
    /// <remarks>
    /// The percentage, in milliunits, of the transaction that the App Store has refunded or revoked.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/revocationpercentage</para>
    /// </remarks>
    /// <value>App Store 已退款或撤销的交易金额所占的百分比（以千分比为单位） / The percentage, in milliunits, of the transaction that the App Store has refunded or revoked</value>
    public long? RevocationPercentage { get; set; }
}