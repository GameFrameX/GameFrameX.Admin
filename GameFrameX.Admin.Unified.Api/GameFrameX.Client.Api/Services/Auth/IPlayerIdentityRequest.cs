namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>协议保留的账号标识仅用于与已验证的玩家会话核对。</summary>
internal interface IPlayerIdentityRequest
{
    long UserId { get; }
}
