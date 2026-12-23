using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>同连接、同事务内先增兼容列，回填核对后才收紧约束；实现不管理事务。</summary>
public interface IOwnershipMigrationSchema
{
    /// <summary>补齐已完成迁移数据库的增量运营结构，返回是否实际执行升级。</summary>
    bool UpgradeOperationalSchema(ISqlSugarClient db) => false;
    /// <summary>核对历史结构后准备过渡列；阻断差异须由调用方报告且禁止继续迁移。</summary>
    OwnershipMigrationResult Prepare(ISqlSugarClient db);
    void Complete(ISqlSugarClient db);
    OwnershipMigrationResult Verify(ISqlSugarClient db);
}
