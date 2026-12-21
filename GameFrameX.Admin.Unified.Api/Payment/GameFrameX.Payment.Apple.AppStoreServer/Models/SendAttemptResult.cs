// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text.Json.Serialization;

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// App Store 服务器尝试向您的服务器发送服务器通知时记录的成功或错误信息。
/// </summary>
/// <remarks>
/// The success or error information the App Store server records when it attempts to send a server notification to your server.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/sendattemptresult</para>
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SendAttemptResult
{
    /// <summary>
    /// 成功。
    /// </summary>
    /// <remarks>
    /// Success.
    /// </remarks>
    SUCCESS,

    /// <summary>
    /// 超时。
    /// </summary>
    /// <remarks>
    /// Timed out.
    /// </remarks>
    TIMED_OUT,

    /// <summary>
    /// TLS 问题。
    /// </summary>
    /// <remarks>
    /// TLS issue.
    /// </remarks>
    TLS_ISSUE,

    /// <summary>
    /// 循环重定向。
    /// </summary>
    /// <remarks>
    /// Circular redirect.
    /// </remarks>
    CIRCULAR_REDIRECT,

    /// <summary>
    /// 无响应。
    /// </summary>
    /// <remarks>
    /// No response.
    /// </remarks>
    NO_RESPONSE,

    /// <summary>
    /// Socket 问题。
    /// </summary>
    /// <remarks>
    /// Socket issue.
    /// </remarks>
    SOCKET_ISSUE,

    /// <summary>
    /// 不支持的字符集。
    /// </summary>
    /// <remarks>
    /// Unsupported charset.
    /// </remarks>
    UNSUPPORTED_CHARSET,

    /// <summary>
    /// 无效响应。
    /// </summary>
    /// <remarks>
    /// Invalid response.
    /// </remarks>
    INVALID_RESPONSE,

    /// <summary>
    /// 连接过早关闭。
    /// </summary>
    /// <remarks>
    /// Premature close.
    /// </remarks>
    PREMATURE_CLOSE,

    /// <summary>
    /// 不成功的 HTTP 响应代码。
    /// </summary>
    /// <remarks>
    /// Unsuccessful HTTP response code.
    /// </remarks>
    UNSUCCESSFUL_HTTP_RESPONSE_CODE,

    /// <summary>
    /// 其他。
    /// </summary>
    /// <remarks>
    /// Other.
    /// </remarks>
    OTHER,
}