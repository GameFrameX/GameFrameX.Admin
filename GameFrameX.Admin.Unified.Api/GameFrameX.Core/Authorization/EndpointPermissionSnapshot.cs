
namespace GameFrameX.Core.Authorization;

/// <summary>
/// 请求期端点权限目录快照：一次构建完成的完整目录，带递增版本。读者只会拿到完整的一份快照，不会读到构建中的半成品。
/// </summary>
public sealed record EndpointPermissionSnapshot
{
    /// <summary>构建版本号，每次成功构建递增；失败不产生新版本。</summary>
    public long Version { get; init; }

    /// <summary>构建完成时刻的 Unix 秒。</summary>
    public long BuiltAtUnixSeconds { get; init; }

    /// <summary>按完整端点键索引的目录项。字典在构建完成后不再修改，发布后只读。</summary>
    public Dictionary<string, EndpointPermissionEntry> Entries { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>端点键数量。</summary>
    public int Count => Entries.Count;
}
