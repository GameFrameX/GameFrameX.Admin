using System.Data;
using SqlSugar;
using DbType = SqlSugar.DbType;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>普通启动与维护共享的数据库门禁；未完成的旧库禁止进入结构初始化和种子阶段。</summary>
public static class OwnershipMigrationDatabaseGate
{
    public const string CheckpointTable = "system_ownership_migration_entity";
    private const long LockKey = 731094108410;

    /// <summary>创建不带业务过滤器与审计回调的独占维护连接，连接由调用方释放。</summary>
    public static SqlSugarClient Open(ConnectionConfig source)
    {
        var config = new ConnectionConfig { ConfigId = "main", DbType = source.DbType, ConnectionString = source.ConnectionString };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        config.IsAutoCloseConnection = false;
        if (config.DbType == DbType.Sqlite) { EnsureSqliteDataDirectory(config.ConnectionString); }
        var db = new SqlSugarClient(config);
        db.Ado.Open();
        return db;
    }

    /// <summary>取得跨实例会话锁；SQLite 的互斥由随后立即取得的事务写锁保证。</summary>
    public static IDisposable Acquire(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            if (!Convert.ToBoolean(db.Ado.GetScalar($"SELECT pg_try_advisory_lock({LockKey})")))
                { throw new InvalidOperationException("另一个宿主正在初始化或迁移数据库。"); }
        }
        else { if (db.CurrentConnectionConfig.DbType == DbType.Sqlite)
            { db.Ado.ExecuteCommand("PRAGMA busy_timeout=5000"); } }
        return new Lease(db);
    }

    /// <summary>使用事务内元数据读取，避免缓存把回滚后的临时表当成已完成结构。</summary>
    public static string[] Tables(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
            { return db.Ado.SqlQuery<string>("SELECT tablename FROM pg_tables WHERE schemaname=current_schema() ORDER BY tablename").ToArray(); }
        if (db.CurrentConnectionConfig.DbType == DbType.Sqlite)
            { return db.Ado.SqlQuery<string>("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name").ToArray(); }
        return db.DbMaintenance.GetTableInfoList(false).Select(table => table.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    public static string Quote(ISqlSugarClient db, string name) => db.Queryable<MigrationCheckpoint>().SqlBuilder.GetTranslationTableName(name);

    /// <summary>只认可本版本单行完成标记；无标记的任何非空结构均视为待维护旧库。</summary>
    public static long? CompletedApplication(ISqlSugarClient db)
    {
        if (!Tables(db).Contains(CheckpointTable)) { return null; }
        // 保留提供者返回的原始值，避免 ORM 将 NULL、文本或小数折叠为合法整数标记。
        using (var reader = db.Ado.GetDataReader(db.Queryable<MigrationCheckpoint>().ToSql().Key))
        {
            if (!reader.Read()
                || !TryReadInteger(reader["version"], out var version) || version != 1
                || !TryReadInteger(reader[OwnershipColumnNames.ApplicationIdentifier], out var applicationId) || applicationId < 0
                || (applicationId == 0 && reader["backup_id"] is not "fresh-install")
                || reader.Read())
                { throw new InvalidOperationException("迁移完成标记不完整或版本不匹配。"); }
            return applicationId;
        }
    }

    /// <summary>只接受提供者的整数或无损十进制整数，不转换 NULL、文本、布尔或浮点值。</summary>
    private static bool TryReadInteger(object value, out long result)
    {
        switch (value)
        {
            case sbyte number: result = number; return true;
            case byte number: result = number; return true;
            case short number: result = number; return true;
            case ushort number: result = number; return true;
            case int number: result = number; return true;
            case uint number: result = number; return true;
            case long number: result = number; return true;
            case ulong number when number <= long.MaxValue: result = (long)number; return true;
            case decimal number when number >= long.MinValue && number <= long.MaxValue && decimal.Truncate(number) == number:
                result = (long)number;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    /// <summary>与所有回填同事务落盘，不创建中途成功状态。</summary>
    public static void MarkCompleted(ISqlSugarClient db, long applicationId, string backupId)
    {
        db.CodeFirst.InitTables<MigrationCheckpoint>();
        db.Insertable(new MigrationCheckpoint { Version = 1, ApplicationId = applicationId, BackupId = backupId }).ExecuteCommand();
    }

    /// <summary>锁定所有现存基表，阻止仍在运行的旧写入者与迁移交错。</summary>
    public static void LockTables(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL) { return; }
        db.Ado.ExecuteCommand("SET LOCAL lock_timeout='5s'");
        foreach (var table in Tables(db))
            { db.Ado.ExecuteCommand($"LOCK TABLE {Quote(db, table)} IN ACCESS EXCLUSIVE MODE"); }
    }

    /// <summary>普通启动只允许空库初始化或已完成库；已有库不再交给通用 CodeFirst 改写历史列。</summary>
    public static void InitializeFreshOrCheck(ConnectionConfig config, Action<ISqlSugarClient> initialize)
    {
        using (var db = Open(config))
        {
            using (var lease = Acquire(db))
            {
                db.Ado.BeginTran(IsolationLevel.Serializable);
                try
                {
                    var completed = CompletedApplication(db);
                    if (completed == null)
                    {
                        if (Tables(db).Length != 0)
                            { throw new InvalidOperationException("旧库或未完成库禁止普通启动；请先使用 OwnershipMigration=simulate/apply/verify 维护入口。"); }
                        initialize(db);
                        ApplicationReferences.Ensure(db, true);
                        MarkCompleted(db, 0, "fresh-install");
                    }
                    else { if (new OwnershipMigrationSchema().Verify(db).HasBlockingDifferences)
                        { throw new InvalidOperationException("已完成库的归属结构不完整，禁止启动和自动修补。"); }
                    else { ApplicationReferences.Ensure(db, false); } }
                    db.Ado.CommitTran();
                }
                catch { db.Ado.RollbackTran(); throw; }
            }
        }
    }

    /// <summary>新装创建完整实体结构并完成归属约束，不创建应用或任何业务授权。</summary>
    public static void EnsureReady(ConnectionConfig config) => InitializeFreshOrCheck(config, db =>
    {
        foreach (var type in typeof(GameFrameX.Entity.Business.ApplicationEntity).Assembly.GetTypes()
                     .Where(type => type.IsClass && !type.IsAbstract && type.IsDefined(typeof(SugarTable), false))
                     .Where(SqlSugarEntityBoundary.IsMainDatabaseTable))
            { db.CodeFirst.InitTables(type); }
        var schema = new OwnershipMigrationSchema();
        var preparation = schema.Prepare(db);
        if (preparation.HasBlockingDifferences)
            { throw new InvalidOperationException(string.Join("；", preparation.Differences.Select(item => $"{item.Table}/{item.Key} {item.Detail}"))); }
        schema.Complete(db);
        OwnershipMigrationSchema.RequireFreshBindingOwnership(db);
        var result = schema.Verify(db);
        if (result.HasBlockingDifferences)
            { throw new InvalidOperationException("新装归属结构验证失败：" + string.Join(";", result.Differences.Where(item => item.Blocking).Select(item => item.Table + "/" + item.Code))); }
    });

    /// <summary>
    /// 确保 SQLite 连接串中 DataSource 指向文件的父目录存在（相对路径按进程工作目录解析，与 Microsoft.Data.Sqlite 一致）。
    /// </summary>
    private static void EnsureSqliteDataDirectory(string connectionString)
    {
        foreach (var segment in connectionString.Split(';'))
        {
            var separatorIndex = segment.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = segment[..separatorIndex].Trim();
            if (!string.Equals(key, "DataSource", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "Data Source", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dataSource = segment[(separatorIndex + 1)..].Trim();
            if (dataSource.Contains(":memory:"))
            {
                return;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            return;
        }
    }
    /// <summary>完成凭据由 ORM 映射，以沿用当前连接提供者的列类型与标识符规则。</summary>
    [SugarTable(CheckpointTable)]
    [GameFrameX.Entity.Routing.PlatformTable]
    public sealed class MigrationCheckpoint
    {
        [SugarColumn(ColumnName = "version", IsPrimaryKey = true)]
        public int Version { get; set; }
        [SugarColumn(ColumnName = OwnershipColumnNames.ApplicationIdentifier)]
        public long ApplicationId { get; set; }
        [SugarColumn(ColumnName = "backup_id", Length = GameFrameX.Entity.EntityStringLength.Length256)]
        public string BackupId { get; set; } = "";
    }

    private sealed class Lease : IDisposable
    {
        private readonly ISqlSugarClient db;
        public Lease(ISqlSugarClient db) { this.db = db; }
        public void Dispose()
        {
            if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
                { db.Ado.GetScalar($"SELECT pg_advisory_unlock({LockKey})"); }
        }
    }
}
