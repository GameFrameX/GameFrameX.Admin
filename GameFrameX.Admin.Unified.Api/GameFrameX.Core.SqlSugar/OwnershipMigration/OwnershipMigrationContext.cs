using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>显式指定的存量单游戏目标应用，不允许从账号或首条业务数据推断。</summary>
public sealed record OwnershipMigrationContext(long ApplicationId);

/// <summary>不含业务载荷的逐表可复核差异；阻断项禁止提交和切换。</summary>
public sealed record OwnershipMigrationDifference(string Table, string Key, string Code, string Detail, bool Blocking = true);

/// <summary>迁移前后的物理行数对账。</summary>
public sealed record OwnershipMigrationCount(string Table, long Before, long After);

/// <summary>归属、权限或结构核对结果，未知记录必须明确列入差异。</summary>
public sealed class OwnershipMigrationResult
{
    public List<OwnershipMigrationDifference> Differences { get; } = new();
    public List<OwnershipMigrationCount> Counts { get; } = new();
    public bool HasBlockingDifferences => Differences.Any(item => item.Blocking);
}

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

/// <summary>存量业务归属、可信玩家档案和审计隔离；模拟必须支持原始旧结构。</summary>
public interface IOwnershipDataMigration
{
    OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context);
    void Apply(ISqlSugarClient db, OwnershipMigrationContext context);
    OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context);
}

/// <summary>精确映射旧账号已有动作，不扩大到其他应用或原本没有的操作。</summary>
public interface IOwnershipGrantMigration
{
    OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context);
    void Apply(ISqlSugarClient db, OwnershipMigrationContext context);
    OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context);
}
