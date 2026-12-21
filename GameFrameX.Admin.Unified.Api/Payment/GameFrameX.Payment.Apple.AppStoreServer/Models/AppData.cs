// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 包含应用元数据和签名应用交易信息的对象。
/// </summary>
/// <remarks>
/// The object that contains the app metadata and signed app transaction information.
/// <para>https://developer.apple.com/documentation/appstoreservernotifications/appdata</para>
/// </remarks>
public class AppData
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
    /// 通知适用的服务器环境，沙盒或生产环境。
    /// </summary>
    /// <remarks>
    /// The server environment that the notification applies to, either sandbox or production.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/environment</para>
    /// </remarks>
    /// <value>通知适用的服务器环境，沙盒或生产环境 / The server environment that the notification applies to, either sandbox or production</value>
    public ApplePayEnvironment? Environment { get; set; }

    /// <summary>
    /// 由 App Store 签名的应用交易信息，采用 JSON Web 签名 (JWS) 格式。
    /// </summary>
    /// <remarks>
    /// App transaction information signed by the App Store, in JSON Web Signature (JWS) format.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/jwsapptransaction</para>
    /// </remarks>
    /// <value>由 App Store 签名的应用交易信息，采用 JSON Web 签名 (JWS) 格式 / App transaction information signed by the App Store, in JSON Web Signature (JWS) format</value>
    public string SignedAppTransactionInfo { get; set; } = null!;
}