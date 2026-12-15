namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 按契约解析后的端点授权描述。描述是结构信息：不含用户、应用成员、对象实例或最终允许结果。
/// </summary>
public sealed record EndpointAuthorizationDescription
{
    /// <summary>规范化 HTTP 方法。</summary>
    public string HttpMethod { get; init; } = string.Empty;

    /// <summary>规范化路由。</summary>
    public string RoutePath { get; init; } = string.Empty;

    /// <summary>实际暴露该动作的具体服务类型。</summary>
    public string ConcreteType { get; init; } = string.Empty;

    /// <summary>实际动作方法。</summary>
    public string ActionMethod { get; init; } = string.Empty;

    /// <summary>身份要求。</summary>
    public AuthorizationIdentity Identity { get; init; }

    /// <summary>资源作用域。</summary>
    public AuthorizationScope Scope { get; init; }

    /// <summary>是否为应用纯读动作。</summary>
    public bool IsReadAction { get; init; }

    /// <summary>去重后的全部声明来源，按来源排序。</summary>
    public IReadOnlyList<AuthorizationDeclaration> Sources { get; init; } = Array.Empty<AuthorizationDeclaration>();

    /// <summary>解析理由，逐条说明每个维度取值的依据。</summary>
    public IReadOnlyList<string> Reasons { get; init; } = Array.Empty<string>();

    /// <summary>阻断诊断；非空时不得进入目录。</summary>
    public IReadOnlyList<AuthorizationConflict> Conflicts { get; init; } = Array.Empty<AuthorizationConflict>();

    /// <summary>完整端点键。</summary>
    public string Key => HttpMethod + " " + RoutePath;

    /// <summary>是否匿名可访问。</summary>
    public bool IsPublic => Identity == AuthorizationIdentity.Anonymous;

    /// <summary>是否仅需登录。</summary>
    public bool IsAuthenticatedOnly => Identity == AuthorizationIdentity.AuthenticatedOnly;

    /// <summary>是否平台级操作。</summary>
    public bool IsPlatformScoped => Scope == AuthorizationScope.Platform;

    /// <summary>是否混合资源入口。</summary>
    public bool IsMixedScoped => Scope == AuthorizationScope.Mixed;
}
