using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>存量业务归属、可信玩家档案和审计隔离；模拟必须支持原始旧结构。</summary>
public interface IOwnershipDataMigration
{
    OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context);
    void Apply(ISqlSugarClient db, OwnershipMigrationContext context);
    OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context);
}
