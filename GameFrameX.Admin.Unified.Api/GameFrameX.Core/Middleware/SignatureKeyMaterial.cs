namespace GameFrameX.Core.Middleware;

/// <summary>
/// 参与验签的生效密钥材料，携带实际凭证主键与原应用，供业务边界重新核验。
/// </summary>
/// <param name="Kid">Key ID。</param>
/// <param name="Secret">HMAC 密钥明文。</param>
/// <param name="KeyId">实际凭证记录主键。</param>
/// <param name="ApplicationId">验签时凭证绑定的原应用。</param>
public sealed record SignatureKeyMaterial(string Kid, string Secret, long KeyId = 0, long ApplicationId = 0);
