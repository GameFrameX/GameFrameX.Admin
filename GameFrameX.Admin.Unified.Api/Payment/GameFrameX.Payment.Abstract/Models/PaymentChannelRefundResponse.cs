// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract.Models;

/// <summary>
/// 渠道退款发起 / 消费信息上报结果。
/// </summary>
/// <remarks>
/// The result of a channel refund initiation or consumption information report.
/// </remarks>
public sealed class PaymentChannelRefundResponse
{
    /// <summary>
    /// 是否成功。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the operation succeeded.
    /// </remarks>
    /// <value>是否成功 / Whether the operation succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 失败时的错误消息（含渠道返回的错误码与描述）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the error message on failure (including the error code and description returned by the channel).
    /// </remarks>
    /// <value>错误消息 / Error message</value>
    public string ErrorMessage { get; set; } = string.Empty;

    /// <summary>
    /// 渠道退款单号（如支付宝退款后的 trade_no；渠道未返回时为空）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel refund identifier (such as the trade_no of an Alipay order after the refund); empty when the channel returns none.
    /// </remarks>
    /// <value>渠道退款单号 / Channel refund identifier</value>
    public string ChannelRefundId { get; set; } = string.Empty;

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
    /// <param name="channelRefundId">渠道退款单号；为 null 时按空字符串处理 / Channel refund identifier; treated as an empty string when null</param>
    /// <param name="rawResponse">渠道原始响应；为 null 时按空字符串处理 / Raw channel response; treated as an empty string when null</param>
    /// <returns>成功结果实例 / The successful result instance</returns>
    public static PaymentChannelRefundResponse Success(string channelRefundId, string rawResponse)
    {
        return new PaymentChannelRefundResponse
        {
            IsSuccess = true,
            ChannelRefundId = channelRefundId ?? string.Empty,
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
    /// <returns>失败结果实例 / The failed result instance</returns>
    public static PaymentChannelRefundResponse Fail(string errorMessage, string rawResponse = "")
    {
        return new PaymentChannelRefundResponse
        {
            IsSuccess = false,
            ErrorMessage = errorMessage ?? string.Empty,
            RawResponse = rawResponse ?? string.Empty,
        };
    }
}
