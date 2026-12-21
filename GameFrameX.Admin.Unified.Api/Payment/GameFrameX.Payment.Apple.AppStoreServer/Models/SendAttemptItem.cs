// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// App Store 服务器尝试向您的服务器发送服务器通知时记录的成功或错误信息。
/// </summary>
/// <remarks>
/// The success or error information the App Store server records when it attempts to send a server notification to your server.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/sendattemptitem</para>
/// </remarks>
public class SendAttemptItem
{
    /// <summary>
    /// App Store 服务器尝试发送通知的日期。
    /// </summary>
    /// <remarks>
    /// The date the App Store server attempts to send a notification.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/attemptdate</para>
    /// </remarks>
    /// <value>App Store 服务器尝试发送通知的日期 / The date the App Store server attempts to send a notification</value>
    public long? AttemptDate { get; set; }

    /// <summary>
    /// App Store 服务器尝试向您的服务器发送服务器通知时记录的成功或错误信息。
    /// </summary>
    /// <remarks>
    /// The success or error information the App Store server records when it attempts to send a server notification to your server.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/sendattemptresult</para>
    /// </remarks>
    /// <value>App Store 服务器尝试向您的服务器发送服务器通知时记录的成功或错误信息 / The success or error information the App Store server records when it attempts to send a server notification to your server</value>
    public SendAttemptResult? SendAttemptResult { get; set; }
}