namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一次目录级解析的结果：逐键描述与阻断诊断。
/// </summary>
public sealed record AuthorizationCatalogResolution
{
    /// <summary>按端点键排序的描述；重复键只保留首次出现并产生诊断。</summary>
    public IReadOnlyList<EndpointAuthorizationDescription> Descriptions { get; init; } = Array.Empty<EndpointAuthorizationDescription>();

    /// <summary>全部阻断诊断。</summary>
    public IReadOnlyList<AuthorizationConflict> Conflicts { get; init; } = Array.Empty<AuthorizationConflict>();
}
