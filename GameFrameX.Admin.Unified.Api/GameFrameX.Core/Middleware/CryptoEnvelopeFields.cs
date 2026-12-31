namespace GameFrameX.Core.Middleware;

/// <summary>固定报文字段，保留原始大小写，独立于内部成员命名。</summary>
internal static class CryptoEnvelopeFields
{
    /// <summary>报文字段 <c>v</c>。</summary>
    internal const string Version = "v";

    /// <summary>报文字段 <c>kid</c>。</summary>
    internal const string KeyIdentifier = "kid";

    /// <summary>报文字段 <c>mid</c>。</summary>
    internal const string MessageIdentifier = "mid";

    /// <summary>报文字段 <c>ts</c>。</summary>
    internal const string Timestamp = "ts";

    /// <summary>报文字段 <c>iv</c>。</summary>
    internal const string InitializationVector = "iv";

    /// <summary>报文字段 <c>ct</c>。</summary>
    internal const string Ciphertext = "ct";
}