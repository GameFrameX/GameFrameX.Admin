namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一条授权声明及其来源。来源写成 <c>类型全名::成员名</c>，可追溯到具体类型与方法。
/// </summary>
public sealed record AuthorizationDeclaration(AuthorizationMarker Marker, AuthorizationDeclarationLevel Level, string Source);
