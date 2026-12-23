using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>归属、权限或结构核对结果，未知记录必须明确列入差异。</summary>
public sealed class OwnershipMigrationResult
{
    public List<OwnershipMigrationDifference> Differences { get; } = new();
    public List<OwnershipMigrationCount> Counts { get; } = new();
    public bool HasBlockingDifferences => Differences.Any(item => item.Blocking);
}
