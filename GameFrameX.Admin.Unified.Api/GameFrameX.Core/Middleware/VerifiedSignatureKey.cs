namespace GameFrameX.Core.Middleware;

/// <summary>仅在 HMAC 与重放校验成功后保存的凭证身份；业务使用前重新核验该记录。</summary>
public sealed record VerifiedSignatureKey(long KeyId, long ApplicationId, string Kid)
{
    public bool IsPlayerSession { get; init; }
}