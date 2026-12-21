// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Apple.Models.Verification;

namespace GameFrameX.Payment.Apple.Models.Receipt;

/// <summary>
/// Apple verifyReceipt 响应中的收据主体，包含应用信息、收据时间与应用内购买记录。
/// </summary>
/// <remarks>
/// The receipt body of an Apple verifyReceipt response, holding the application information, receipt dates and in-app purchase records.
/// </remarks>
public class AppleReceiptVerificationInfo
{
    /// <summary>
    /// 获取或设置收据所属应用的 Bundle ID；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the bundle ID of the application the receipt belongs to; null when Apple returns none.
    /// </remarks>
    /// <value>应用 Bundle ID / Application bundle ID</value>
    public string? BundleId { get; set; }
    /// <summary>
    /// 获取或设置购买时的应用版本；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application version at the time of purchase; null when Apple returns none.
    /// </remarks>
    /// <value>应用版本 / Application version</value>
    public string? ApplicationVersion { get; set; }
    /// <summary>
    /// 获取或设置收据创建日期，Apple 格式的日期字符串；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the receipt creation date as an Apple-formatted date string; null when Apple returns none.
    /// </remarks>
    /// <value>收据创建日期 / Receipt creation date</value>
    public string? ReceiptCreationDate { get; set; }
    /// <summary>
    /// 获取或设置收据创建日期的 UNIX 毫秒时间戳字符串；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the receipt creation date as a UNIX millisecond timestamp string; null when Apple returns none.
    /// </remarks>
    /// <value>收据创建日期（毫秒时间戳） / Receipt creation date in milliseconds</value>
    public string? ReceiptCreationDateMs { get; set; }
    /// <summary>
    /// 获取或设置 Apple 处理验证请求的日期，Apple 格式的日期字符串；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the date on which Apple processed the verification request as an Apple-formatted date string; null when Apple returns none.
    /// </remarks>
    /// <value>请求日期 / Request date</value>
    public string? RequestDate { get; set; }
    /// <summary>
    /// 获取或设置 Apple 处理验证请求日期的 UNIX 毫秒时间戳字符串；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the date on which Apple processed the verification request as a UNIX millisecond timestamp string; null when Apple returns none.
    /// </remarks>
    /// <value>请求日期（毫秒时间戳） / Request date in milliseconds</value>
    public string? RequestDateMs { get; set; }
    /// <summary>
    /// 获取或设置收据中的应用内购买记录列表，默认为空列表。
    /// </summary>
    /// <remarks>
    /// Gets or sets the in-app purchase records in the receipt; an empty list by default.
    /// </remarks>
    /// <value>应用内购买记录列表 / In-app purchase record list</value>
    public List<AppleVerificationTransactionInfo> InApp { get; set; } = new();
}