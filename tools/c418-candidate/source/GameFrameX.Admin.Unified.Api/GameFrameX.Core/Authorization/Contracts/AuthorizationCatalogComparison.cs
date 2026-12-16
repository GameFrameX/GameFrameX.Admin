namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 新旧描述的只读对照。旧侧来自端点元数据直接读取的标记，新侧来自按契约解析的描述；只比较，不写库、不触发同步。
/// </summary>
public static class AuthorizationCatalogComparison
{
    /// <summary>维度：身份要求。</summary>
    public const string IdentityDimension = "identity";

    /// <summary>维度：资源作用域。</summary>
    public const string ScopeDimension = "scope";

    /// <summary>维度：纯读动作。</summary>
    public const string ReadActionDimension = "read-action";

    /// <summary>
    /// 逐键比较，输出按端点键、维度排序的差异。只在新旧都存在的键上比较；缺失或多出的键由调用方按对账处理。
    /// </summary>
    /// <param name="previous">旧侧标记，按完整端点键索引。</param>
    /// <param name="current">新侧描述。</param>
    public static IReadOnlyList<AuthorizationCatalogDifference> Compare(IReadOnlyDictionary<string, AuthorizationEndpointFlags> previous, IEnumerable<EndpointAuthorizationDescription> current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var differences = new List<AuthorizationCatalogDifference>();
        foreach (var description in current)
        {
            if (!previous.TryGetValue(description.Key, out var flags))
            {
                continue;
            }

            var sources = string.Join("|", description.Sources.Select(s => s.Source));
            var previousIdentity = Identity(flags);
            if (previousIdentity != description.Identity)
            {
                differences.Add(new AuthorizationCatalogDifference(description.Key, IdentityDimension, previousIdentity.ToString(), description.Identity.ToString(), sources));
            }

            var previousScope = Scope(flags);
            if (previousScope != description.Scope)
            {
                differences.Add(new AuthorizationCatalogDifference(description.Key, ScopeDimension, previousScope.ToString(), description.Scope.ToString(), sources));
            }

            if (flags.IsReadAction != description.IsReadAction)
            {
                differences.Add(new AuthorizationCatalogDifference(description.Key, ReadActionDimension, flags.IsReadAction.ToString(), description.IsReadAction.ToString(), sources));
            }
        }

        return differences.OrderBy(d => d.Key, StringComparer.Ordinal).ThenBy(d => d.Dimension, StringComparer.Ordinal).ToList();
    }

    /// <summary>把端点元数据直接读到的标记按运行期顺序折成身份要求。</summary>
    public static AuthorizationIdentity Identity(AuthorizationEndpointFlags flags)
    {
        if (flags.IsPublic) return AuthorizationIdentity.Anonymous;
        return flags.IsAuthenticatedOnly ? AuthorizationIdentity.AuthenticatedOnly : AuthorizationIdentity.Authenticated;
    }

    /// <summary>把端点元数据直接读到的标记折成资源作用域。</summary>
    public static AuthorizationScope Scope(AuthorizationEndpointFlags flags)
    {
        if (flags.IsMixedScoped) return AuthorizationScope.Mixed;
        return flags.IsPlatformScoped ? AuthorizationScope.Platform : AuthorizationScope.Application;
    }
}
