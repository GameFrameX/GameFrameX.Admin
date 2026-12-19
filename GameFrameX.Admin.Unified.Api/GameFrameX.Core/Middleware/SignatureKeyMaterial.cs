namespace GameFrameX.Core.Middleware;

/// <summary>
/// 参与验签的生效密钥材料，携带实际凭证主键与原应用，供业务边界重新核验。
/// </summary>
/// <param name="Kid">Key ID。</param>
/// <param name="Secret">HMAC 密钥明文。</param>
/// <param name="KeyId">实际凭证记录主键。</param>
/// <param name="ApplicationId">验签时凭证绑定的原应用。</param>
public sealed record SignatureKeyMaterial(string Kid, string Secret, long KeyId = 0, long ApplicationId = 0);

/// <summary>仅在 HMAC 与重放校验成功后保存的凭证身份；业务使用前重新核验该记录。</summary>
public sealed record VerifiedSignatureKey(long KeyId, long ApplicationId, string Kid)
{
    public bool IsPlayerSession { get; init; }
}