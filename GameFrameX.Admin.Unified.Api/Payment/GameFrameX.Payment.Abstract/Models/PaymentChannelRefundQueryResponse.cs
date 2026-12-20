// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract.Models;

/// <summary>
/// 渠道退款状态查询结果。
/// </summary>
/// <remarks>
/// The refund status query result of a channel.
/// </remarks>
public sealed class PaymentChannelRefundQueryResponse
{
    /// <summary>
    /// 查询是否成功（渠道接口调用成功；具体状态看 <see cref="Status"/>）。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the query succeeded (the channel API call succeeded; the actual status is in <see cref="Status"/>).
    /// </remarks>
    /// <value>查询是否成功 / Whether the query succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 查询失败时的错误消息。
    /// </summary>
    /// <remarks>
    /// Gets or sets the error message when the query fails.
    /// </remarks>
    /// <value>错误消息 / Error message</value>
    public string ErrorMessage { get; set; } = string.Empty;

    /// <summary>
    /// 渠道侧退款状态（归一枚举）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the refund status on the channel side (normalized enumeration).
    /// </remarks>
    /// <value>渠道侧退款状态 / Channel-side refund status</value>
    public RefundChannelStatusEnum Status { get; set; }

    /// <summary>
    /// 渠道原始响应（审计留档）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the raw channel response (kept for audit).
    /// </remarks>
    /// <value>渠道原始响应 / Raw channel response</value>
    public string RawResponse { get; set; } = string.Empty;

    /// <summary>
    /// 创建成功结果。
    /// </summary>
    /// <remarks>
    /// Creates a successful result.
    /// </remarks>
    /// <param name="status">归一后的渠道退款状态 / Normalized channel refund status</param>
    /// <param name="rawResponse">渠道原始响应；为 null 时按空字符串处理 / Raw channel response; treated as an empty string when null</param>
    /// <returns>成功结果实例 / The successful result instance</returns>
    public static PaymentChannelRefundQueryResponse Success(RefundChannelStatusEnum status, string rawResponse)
    {
        return new PaymentChannelRefundQueryResponse
        {
            IsSuccess = true,
            Status = status,
            RawResponse = rawResponse ?? string.Empty,
        };
    }

    /// <summary>
    /// 创建失败结果。
    /// </summary>
    /// <remarks>
    /// Creates a failed result.
    /// </remarks>
    /// <param name="errorMessage">错误消息；为 null 时按空字符串处理 / Error message; treated as an empty string when null</param>
    /// <param name="rawResponse">渠道原始响应（可选） / Raw channel response (optional)</param>
    /// <returns>失败结果实例，状态为 <see cref="RefundChannelStatusEnum.Unknown"/> / The failed result instance, whose status is <see cref="RefundChannelStatusEnum.Unknown"/></returns>
    public static PaymentChannelRefundQueryResponse Fail(string errorMessage, string rawResponse = "")
    {
        return new PaymentChannelRefundQueryResponse
        {
            IsSuccess = false,
            Status = RefundChannelStatusEnum.Unknown,
            ErrorMessage = errorMessage ?? string.Empty,
            RawResponse = rawResponse ?? string.Empty,
        };
    }
}
