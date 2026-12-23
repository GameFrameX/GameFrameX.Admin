using System.Data;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business;
using SqlSugar;
using DbType = SqlSugar.DbType;

namespace GameFrameX.Application.OwnershipMigration;

/// <summary>在同一连接、同一事务内协调结构、业务与精确授权迁移，任一失败整体回滚。</summary>
public sealed class OwnershipMigrationCoordinator
{
    private readonly IOwnershipMigrationSchema schema;
    private readonly IOwnershipDataMigration data;
    private readonly IOwnershipGrantMigration grants;

    /// <summary>模块只使用协调器提供的连接，不拥有事务和提交权。</summary>
    public OwnershipMigrationCoordinator(IOwnershipMigrationSchema schema, IOwnershipDataMigration data, IOwnershipGrantMigration grants)
    {
        this.schema = schema;
        this.data = data;
        this.grants = grants;
    }
    /// <summary>模拟不准备结构；实施要求备份与暂停，完成库只校验，不重复推断和授权。</summary>
    public OwnershipMigrationReport Run(ISqlSugarClient db, string mode, long applicationId, bool writesPaused = false, string backupId = "")
    {
        if (mode is not ("simulate" or "apply" or "verify")) { throw new ArgumentException("维护模式必须为 simulate、apply 或 verify。"); }
        if (applicationId <= 0) { throw new ArgumentException("必须显式配置正数 MigrationApplicationId。"); }
        if (mode == "apply" && (!writesPaused || string.IsNullOrWhiteSpace(backupId) || backupId.Length > 256))
            { throw new ArgumentException("apply 必须提供 MigrationWritesPaused=true 与有效 MigrationBackupId。"); }
        var report = new OwnershipMigrationReport { Mode = mode, ApplicationId = applicationId };
        using (var lease = OwnershipMigrationDatabaseGate.Acquire(db))
        {
            db.Ado.BeginTran(mode == "apply" || db.CurrentConnectionConfig.DbType == DbType.Sqlite ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead);
            try
            {
                if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL && mode != "apply")
                    { db.Ado.ExecuteCommand("SET TRANSACTION READ ONLY"); }
                if (mode == "apply")
                {
                    OwnershipMigrationDatabaseGate.LockTables(db);
                }
                var tables = OwnershipMigrationDatabaseGate.Tables(db);
                var counts = tables.ToDictionary(table => table, table => db.Ado.GetLong($"SELECT COUNT(*) FROM {OwnershipMigrationDatabaseGate.Quote(db, table)}"));
                var completed = OwnershipMigrationDatabaseGate.CompletedApplication(db);
                report.Classification = completed.HasValue ? (completed == 0 ? "fresh-completed" : "completed")
                    : OwnershipMigrationDatabaseGate.Tables(db).Length == 0 ? "empty" : "legacy";
                Merge(OwnershipMigrationSchema.InspectScheduleEvidence(db));
                Merge(OwnershipMigrationPlatformBaseline.Inspect(db));
                if (report.Result.HasBlockingDifferences)
                {
                    CaptureCounts();
                    db.Ado.RollbackTran();
                    return report;
                }
                if (completed.HasValue)
                {
                    if (completed != 0 && completed != applicationId)
                        { Difference("TARGET_MISMATCH", "完成标记属于另一目标应用。"); }
                    var upgraded = !report.Result.HasBlockingDifferences && mode == "apply" && schema.UpgradeOperationalSchema(db);
                    Merge(schema.Verify(db));
                    if (completed != 0)
                    {
                        Merge(data.Verify(db, new(applicationId)));
                        Merge(grants.Verify(db, new(applicationId)));
                    }
                    report.CanSwitch = !report.Result.HasBlockingDifferences;
                    CaptureCounts();
                    if (upgraded && report.CanSwitch)
                    {
                        db.Ado.CommitTran();
                        report.Committed = true;
                    }
                    else { db.Ado.RollbackTran(); }
                    return report;
                }
                if (report.Classification == "empty")
                {
                    Difference("FRESH_INSTALL_REQUIRED", "空库应通过普通宿主初始化，不执行存量归属推断。");
                    db.Ado.RollbackTran();
                    return report;
                }
                InspectTarget();
                Merge(data.Inspect(db, new(applicationId)));
                Merge(grants.Inspect(db, new(applicationId)));
                if (mode == "verify") { Difference("CHECKPOINT_MISSING", "缺少完成标记，不允许切换。"); }
                if (mode != "apply" || report.Result.HasBlockingDifferences)
                {
                    CaptureCounts();
                    db.Ado.RollbackTran();
                    return report;
                }
                Merge(schema.Prepare(db));
                if (report.Result.HasBlockingDifferences)
                {
                    CaptureCounts();
                    db.Ado.RollbackTran();
                    return report;
                }
                if (!OwnershipMigrationDatabaseGate.Tables(db).Contains("application_entity"))
                    { db.CodeFirst.InitTables<ApplicationEntity>(); }
                if (!db.Queryable<ApplicationEntity>().Any(item => item.Id == applicationId))
                    { db.Insertable(new ApplicationEntity { Id = applicationId, Name = $"迁移应用 {applicationId}", Code = $"migrated-{applicationId}", IsEnabled = true }).ExecuteCommand(); }
                data.Apply(db, new(applicationId));
                grants.Apply(db, new(applicationId));
                Merge(data.Verify(db, new(applicationId)));
                Merge(grants.Verify(db, new(applicationId)));
                if (!report.Result.HasBlockingDifferences)
                {
                    schema.Complete(db);
                    Merge(schema.Verify(db));
                }
                if (report.Result.HasBlockingDifferences)
                {
                    CaptureCounts();
                    db.Ado.RollbackTran();
                }
                else
                {
                    OwnershipMigrationDatabaseGate.MarkCompleted(db, applicationId, backupId);
                    CaptureCounts();
                    db.Ado.CommitTran();
                    report.Committed = report.CanSwitch = true;
                }
                return report;

                void CaptureCounts()
                {
                    var currentTables = OwnershipMigrationDatabaseGate.Tables(db).ToHashSet(StringComparer.Ordinal);
                    foreach (var table in counts.Keys.Union(currentTables).OrderBy(table => table, StringComparer.Ordinal))
                    {
                        var after = currentTables.Contains(table) ? db.Ado.GetLong($"SELECT COUNT(*) FROM {OwnershipMigrationDatabaseGate.Quote(db, table)}") : 0;
                        report.Result.Counts.Add(new(table, counts.GetValueOrDefault(table), after));
                    }
                }

                void InspectTarget()
                {
                    if (!tables.Contains("application_entity"))
                    {
                        report.Result.Differences.Add(new("application_entity", applicationId.ToString(), "TARGET_WILL_BE_CREATED", "实施将在同一事务建立显式目标应用，不产生隐式成员授权。", false));
                        return;
                    }
                    var ids = db.Queryable<ApplicationEntity>().Select(item => item.Id).ToList();
                    if (ids.Count > 1 || ids.Any(id => id != applicationId)) { Difference("MULTI_APPLICATION_OR_TARGET_CONFLICT", "已有应用与单游戏目标不一致，禁止自动归属。"); }
                }
            }
            catch
            {
                db.Ado.RollbackTran();
                throw;
            }

            void Merge(OwnershipMigrationResult result)
            {
                report.Result.Differences.AddRange(result.Differences);
            }
            void Difference(string code, string detail) => report.Result.Differences.Add(new("system_ownership_migration_entity", applicationId.ToString(), code, detail));
        }
    }
}
