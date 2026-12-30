namespace GameFrameX.Core.Enum.Errors;

/// <summary>传输协议拒绝码（段 203），用于区分签名校验与信封解密错误。</summary>
[ErrorSegment(203, "Transport", "协议域：传输签名与信封解密")]
public enum TransportErrorCode
{
    [ErrorText("签名验证失败", "Signature verification failed")]
    SignatureInvalid = 20300001,

    [ErrorText("签名密钥未知", "Unknown signing key")]
    SigningKeyUnknown = 20300002,

    [ErrorText("签名密钥未生效、已禁用或已过期", "Signing key is inactive or expired")]
    SigningKeyInactive = 20300003,

    [ErrorText("信封密钥未知", "Unknown envelope key")]
    EnvelopeKeyUnknown = 20300004,

    [ErrorText("会话密钥未生效、已禁用或已过期", "Session key is inactive or expired")]
    SessionKeyInactive = 20300005,

    [ErrorText("信封解密失败", "Envelope decryption failed")]
    DecryptionFailed = 20300006,
}
