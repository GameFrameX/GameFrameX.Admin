// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 包含外部购买令牌的负载数据。
/// </summary>
/// <remarks>
/// The payload data that contains an external purchase token.
/// <para>https://developer.apple.com/documentation/appstoreservernotifications/externalpurchasetoken</para>
/// </remarks>
public class ExternalPurchaseToken
{
    /// <summary>
    /// 唯一标识令牌的外部购买令牌字段。
    /// </summary>
    /// <remarks>
    /// The field of an external purchase token that uniquely identifies the token.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/externalpurchaseid</para>
    /// </remarks>
    /// <value>唯一标识令牌的外部购买令牌字段 / The field of an external purchase token that uniquely identifies the token</value>
    public string ExternalPurchaseId { get; set; } = null!;

    /// <summary>
    /// 包含系统创建令牌时的 UNIX 日期（以毫秒为单位）的外部购买令牌字段。
    /// </summary>
    /// <remarks>
    /// The field of an external purchase token that contains the UNIX date, in milliseconds, when the system created the token.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/tokencreationdate</para>
    /// </remarks>
    /// <value>包含系统创建令牌时的 UNIX 日期（以毫秒为单位）的外部购买令牌字段 / The field of an external purchase token that contains the UNIX date, in milliseconds, when the system created the token</value>
    public long? TokenCreationDate { get; set; }

    /// <summary>
    /// App Store 中应用的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of an app in the App Store.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/appappleid</para>
    /// </remarks>
    /// <value>App Store 中应用的唯一标识符 / The unique identifier of an app in the App Store</value>
    public long? AppAppleId { get; set; }

    /// <summary>
    /// 应用的 Bundle ID。
    /// </summary>
    /// <remarks>
    /// The bundle identifier of an app.
    /// <para>https://developer.apple.com/documentation/appstoreservernotifications/bundleid</para>
    /// </remarks>
    /// <value>应用的 Bundle ID / The bundle identifier of an app</value>
    public string BundleId { get; set; } = null!;
}