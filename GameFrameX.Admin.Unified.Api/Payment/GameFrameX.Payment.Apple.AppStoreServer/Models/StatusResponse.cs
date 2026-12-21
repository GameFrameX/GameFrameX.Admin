// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 包含自动续期订阅状态的响应。
/// </summary>
/// <remarks>
/// A response that contains the status of an auto-renewable subscription.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/statusresponse</para>
/// </remarks>
public class StatusResponse
{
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
    /// 订阅所属应用的标识符。
    /// </summary>
    /// <remarks>
    /// The identifier of the app that the subscription belongs to.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/bundleid</para>
    /// </remarks>
    /// <value>订阅所属应用的标识符 / The identifier of the app that the subscription belongs to</value>
    public string? BundleId { get; set; }

    /// <summary>
    /// 订阅所属应用的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of the app that the subscription belongs to.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/appappleid</para>
    /// </remarks>
    /// <value>订阅所属应用的唯一标识符 / The unique identifier of the app that the subscription belongs to</value>
    public long? AppAppleId { get; set; }

    /// <summary>
    /// 包含订阅的订阅组列表。
    /// </summary>
    /// <remarks>
    /// A list of subscription groups that contain the subscription.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/subscriptiongroupidentifieritem</para>
    /// </remarks>
    /// <value>包含订阅的订阅组列表 / A list of subscription groups that contain the subscription</value>
    public List<SubscriptionGroupIdentifierItem>? Data { get; set; }
}