namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>既有协议要求在正文中提供访问令牌。</summary>
internal interface IPlayerAccessTokenRequest : IPlayerIdentityRequest
{
    string AccessToken { get; }
}
