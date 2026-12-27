namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>仅验证本提供方的凭证。认证结果由账号服务统一绑定和签发。</summary>
public interface IGameLoginProvider
{
    string Name { get; }

    /// <summary>续登时重新核对平台应用，防止切换应用后沿用旧令牌。</summary>
    string GetPlatformId(long applicationId, long packageId)
    {
        return string.Empty;
    }

    Task<GameLoginProof?> VerifyAsync(long applicationId, long packageId, System.Text.Json.JsonElement credential, CancellationToken cancellation);
}
