// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 通知数据包含的应用信息。
/// </summary>
/// <remarks>
/// The app information that the notification data contains.
/// <para>https://developer.apple.com/documentation/appstoreservernotifications/data</para>
/// </remarks>
public class Data
{
    /// <summary>
    /// 通知适用的应用的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of the app that the notification applies to.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/appappleid</para>
    /// </remarks>
    /// <value>通知适用的应用的唯一标识符 / The unique identifier of the app that the notification applies to</value>
    public long? AppAppleId { get; set; }

    /// <summary>
    /// 应用的 Bundle ID。
    /// </summary>
    /// <remarks>
    /// The bundle identifier of the app.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/bundleid</para>
    /// </remarks>
    /// <value>应用的 Bundle ID / The bundle identifier of the app</value>
    public string BundleId { get; set; } = null!;

    /// <summary>
    /// 标识 bundle 迭代的版本号。
    /// </summary>
    /// <remarks>
    /// The version of the build that identifies an iteration of the bundle.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/bundleversion</para>
    /// </remarks>
    /// <value>标识 bundle 迭代的版本号 / The version of the build that identifies an iteration of the bundle</value>
    public string BundleVersion { get; set; } = null!;

    /// <summary>
    /// 通知适用的服务器环境，沙盒或生产环境。
    /// </summary>
    /// <remarks>
    /// The server environment that the notification applies to, either sandbox or production.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/environment</para>
    /// </remarks>
    /// <value>通知适用的服务器环境，沙盒或生产环境 / The server environment that the notification applies to, either sandbox or production</value>
    public ApplePayEnvironment? Environment { get; set; }

    /// <summary>
    /// App Store 签名的订阅续期信息，采用 JSON Web Signature (JWS) 格式。
    /// </summary>
    /// <remarks>
    /// Subscription renewal information, signed by the App Store, in JSON Web Signature (JWS) format.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/signedrenewalinfo</para>
    /// </remarks>
    /// <value>App Store 签名的订阅续期信息，采用 JSON Web Signature (JWS) 格式 / Subscription renewal information, signed by the App Store, in JSON Web Signature (JWS) format</value>
    public string SignedRenewalInfo { get; set; } = null!;

    /// <summary>
    /// App Store 签名的交易信息，采用 JSON Web Signature (JWS) 格式。
    /// </summary>
    /// <remarks>
    /// Transaction information, signed by the App Store, in JSON Web Signature (JWS) format.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/signedtransactioninfo</para>
    /// </remarks>
    /// <value>App Store 签名的交易信息，采用 JSON Web Signature (JWS) 格式 / Transaction information, signed by the App Store, in JSON Web Signature (JWS) format</value>
    public string SignedTransactionInfo { get; set; } = null!;

    /// <summary>
    /// App Store 签署通知时自动续期订阅的状态。
    /// </summary>
    /// <remarks>
    /// The status of an auto-renewable subscription as of the time the App Store signs the notification.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/status</para>
    /// </remarks>
    /// <value>App Store 签署通知时自动续期订阅的状态 / The status of an auto-renewable subscription as of the time the App Store signs the notification</value>
    public Status? Status { get; set; }

    /// <summary>
    /// 客户申请退款的原因。
    /// </summary>
    /// <remarks>
    /// The reason the customer requested the refund.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/consumptionrequestreason</para>
    /// </remarks>
    /// <value>客户申请退款的原因 / The reason the customer requested the refund</value>
    public ConsumptionRequestReason? ConsumptionRequestReason { get; set; }
}