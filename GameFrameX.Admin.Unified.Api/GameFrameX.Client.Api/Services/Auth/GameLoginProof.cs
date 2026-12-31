using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>已验证的外部主体或已签发的会话。禁止将主体和凭证写入日志。</summary>
public sealed class GameLoginProof
{
    internal SessionKeyEntity? SourceSession { get; init; }
    internal long? ExistingUserId { get; init; }
    public string Subject { get; init; } = string.Empty;
    public string PlatformId { get; init; } = string.Empty;
    internal string PayerDigest { get; init; } = string.Empty;
    internal Func<long, long, CancellationToken, Task>? SavePaymentSessionAsync { get; init; }
    internal string DeviceMarker { get; init; } = string.Empty;
    internal ClientApiTokenValidationResponse? Session { get; init; }
}