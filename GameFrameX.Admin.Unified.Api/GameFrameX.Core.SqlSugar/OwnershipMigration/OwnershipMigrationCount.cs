using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>迁移前后的物理行数对账。</summary>
public sealed record OwnershipMigrationCount(string Table, long Before, long After);
