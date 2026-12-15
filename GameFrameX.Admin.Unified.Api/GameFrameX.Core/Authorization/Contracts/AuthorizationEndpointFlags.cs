namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 按契约解析前的一份标记集合，供新旧对照逐维度比较。
/// </summary>
public readonly record struct AuthorizationEndpointFlags(bool IsPublic, bool IsAuthenticatedOnly, bool IsPlatformScoped, bool IsMixedScoped, bool IsReadAction);
