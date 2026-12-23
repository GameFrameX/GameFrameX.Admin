using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 发货事件校验结果。
/// </summary>
/// <remarks>
/// Result of a delivery event verification.
/// </remarks>
public sealed class WeChatMiniGameDeliveryVerification
{
    /// <summary>校验是否通过。</summary>
    /// <remarks>Whether the verification passed.</remarks>
    /// <value>校验是否通过 / Whether the verification passed</value>
    public bool Success { get; init; }

    /// <summary>失败原因，文案即微信应答里的 ErrMsg；成功时为 null。</summary>
    /// <remarks>Failure reason, used verbatim as ErrMsg in the WeChat acknowledgement; null on success.</remarks>
    /// <value>失败原因 / Failure reason</value>
    public string? Failure { get; init; }

    /// <summary>校验通过后的支付事实；失败时为 null。</summary>
    /// <remarks>Payment fact after a successful verification; null on failure.</remarks>
    /// <value>支付事实 / Payment fact</value>
    public WeChatMiniGameDeliveryFact? Fact { get; init; }
}
