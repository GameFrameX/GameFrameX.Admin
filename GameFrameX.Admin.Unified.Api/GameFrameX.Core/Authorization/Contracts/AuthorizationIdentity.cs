namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 端点的身份要求。
/// </summary>
public enum AuthorizationIdentity
{
    /// <summary>匿名可访问。</summary>
    Anonymous = 0,

    /// <summary>仅需有效登录态。</summary>
    AuthenticatedOnly = 1,

    /// <summary>需要登录并按作用域授权。</summary>
    Authenticated = 2,
}
