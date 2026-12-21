// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Apple.Models.Verification;

namespace GameFrameX.Payment.Apple.Models.Receipt;

/// <summary>
/// Apple verifyReceipt 接口的响应。状态码为 0 表示验证通过，其它状态码表示失败原因。
/// </summary>
/// <remarks>
/// Response of the Apple verifyReceipt endpoint. Status code 0 means the receipt verified; any other status code indicates the failure reason.
/// </remarks>
public class AppleReceiptVerificationResponse
{
    /// <summary>
    /// 获取或设置 Apple verifyReceipt 状态码：0 表示验证通过，其它值表示失败原因。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple verifyReceipt status code: 0 means the receipt verified; any other value indicates the failure reason.
    /// </remarks>
    /// <value>验证状态码 / Verification status code</value>
    public int Status { get; set; }
    /// <summary>
    /// 获取或设置 Apple 返回的环境（Sandbox 或 Production）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the environment returned by Apple (Sandbox or Production).
    /// </remarks>
    /// <value>环境 / Environment</value>
    public string Environment { get; set; } = string.Empty;

    /// <summary>
    /// 获取一个值，指示 Apple 返回的环境是否为沙盒（区分大小写地等于 <c>Sandbox</c>）。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether the environment returned by Apple is the sandbox (an exact, case-sensitive match of <c>Sandbox</c>).
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> in the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandboxReceipt
    {
        get { return Environment == "Sandbox"; }
    }

    /// <summary>
    /// 获取或设置收据主体；Apple 未返回时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the receipt body; null when Apple returns none.
    /// </remarks>
    /// <value>收据主体 / Receipt body</value>
    public AppleReceiptVerificationInfo? Receipt { get; set; }
    /// <summary>
    /// 获取或设置最近一次的收据信息（用于自动续期订阅），默认为空列表。
    /// </summary>
    /// <remarks>
    /// Gets or sets the latest receipt information (for auto-renewable subscriptions); an empty list by default.
    /// </remarks>
    /// <value>最近一次的收据信息 / Latest receipt information</value>
    public List<AppleVerificationTransactionInfo> LatestReceiptInfo { get; set; } = new();
}