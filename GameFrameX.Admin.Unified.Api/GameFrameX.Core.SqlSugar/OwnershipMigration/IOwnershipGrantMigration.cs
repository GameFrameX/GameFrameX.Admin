using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>精确映射旧账号已有动作，不扩大到其他应用或原本没有的操作。</summary>
public interface IOwnershipGrantMigration
{
    OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context);
    void Apply(ISqlSugarClient db, OwnershipMigrationContext context);
    OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context);
}
