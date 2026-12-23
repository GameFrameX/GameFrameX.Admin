using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 消息推送验签结果。
/// </summary>
/// <remarks>
/// Result of a message push verification.
/// </remarks>
public sealed class WeChatMiniGamePushVerification
{
    /// <summary>验签是否通过。</summary>
    /// <remarks>Whether the verification passed.</remarks>
    /// <value>验签是否通过 / Whether the verification passed</value>
    public bool Success { get; init; }

    /// <summary>失败原因，文案即微信应答里的 ErrMsg；成功时为 null。</summary>
    /// <remarks>Failure reason, used verbatim as ErrMsg in the WeChat acknowledgement; null on success.</remarks>
    /// <value>失败原因 / Failure reason</value>
    public string? Failure { get; init; }

    /// <summary>验签通过后的消息原文：明文模式为请求体，安全模式为解密结果。</summary>
    /// <remarks>Message text after a successful verification: the request body in plaintext mode, the decrypted text in safe mode.</remarks>
    /// <value>消息原文 / Message text</value>
    public string? Message { get; init; }
}
