namespace GameFrameX.Core.Enum.Errors;

/// <summary>传输协议固定的五位拒绝码，客户端按原值区分重新签名和换钥。</summary>
public enum TransportRejection
{
    [ErrorText("签名验证失败", "Signature verification failed")]
    SignatureInvalid = 60101,

    [ErrorText("签名密钥未知", "Unknown signing key")]
    SigningKeyUnknown = 60102,

    [ErrorText("签名密钥未生效、已禁用或已过期", "Signing key is inactive or expired")]
    SigningKeyInactive = 60103,

    [ErrorText("信封密钥未知", "Unknown envelope key")]
    EnvelopeKeyUnknown = 60104,

    [ErrorText("会话密钥未生效、已禁用或已过期", "Session key is inactive or expired")]
    SessionKeyInactive = 60105,

    [ErrorText("信封解密失败", "Envelope decryption failed")]
    DecryptionFailed = 60106,
}
