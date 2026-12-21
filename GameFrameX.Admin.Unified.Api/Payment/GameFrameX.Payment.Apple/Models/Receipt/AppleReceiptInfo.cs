// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.Models.Receipt;

/// <summary>
/// Apple 收据中的一条应用内购买记录。字段均为 Apple 返回的原始字符串。
/// </summary>
/// <remarks>
/// One in-app purchase record in an Apple receipt. Every field is the raw string returned by Apple.
/// </remarks>
public class AppleReceiptInfo
{
    /// <summary>
    /// 获取或设置 Apple 产品 ID；未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple product ID; null when absent.
    /// </remarks>
    /// <value>产品 ID / Product ID</value>
    public string? ProductId { get; set; }

    /// <summary>
    /// 获取或设置 Apple 交易号；未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple transaction ID; null when absent.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public string? TransactionId { get; set; }

    /// <summary>
    /// 获取或设置原始交易号；未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the original transaction ID; null when absent.
    /// </remarks>
    /// <value>原始交易 ID / Original transaction ID</value>
    public string? OriginalTransactionId { get; set; }

    /// <summary>
    /// 获取或设置购买日期的 UNIX 毫秒时间戳字符串；未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase date as a UNIX millisecond timestamp string; null when absent.
    /// </remarks>
    /// <value>购买日期（毫秒时间戳） / Purchase date in milliseconds</value>
    public string? PurchaseDateMs { get; set; }
}