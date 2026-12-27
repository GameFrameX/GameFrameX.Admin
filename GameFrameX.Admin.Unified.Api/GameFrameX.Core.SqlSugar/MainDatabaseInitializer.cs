using System.Data;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.System;
using SqlSugar;
using DbType = SqlSugar.DbType;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 主库启动初始化：按实体 CodeFirst 建表并落成完整性约束，可重复执行；Web / Client / Hub 三宿主共用。
/// </summary>
public static class MainDatabaseInitializer
{
    /// <summary>PostgreSQL 咨询锁键，串行化多实例启动初始化。</summary>
    private const long LockKey = 731094108410;

    private const string ApplicationIdentifierColumn = "application_id";
    private const string UserIdentifierColumn = "user_id";

    /// <summary>同一列按范围取值表达平台或应用归属的混合表。</summary>
    private static readonly Type[] MixedEntityTypes = { typeof(FileEntity), typeof(SystemJobDetailEntity) };

    private sealed record ActiveIndex(Type Type, string Name, string Key, string Predicate);

    /// <summary>有效记录的唯一约束：以部分唯一索引表达，实体特性无法声明。</summary>
    private static readonly ActiveIndex[] ActiveIndexes =
    {
        new(typeof(ApplicationEntity), "ux_application_active_name", "name", "is_deleted = false"),
        new(typeof(GameAppPackageEntity), "ux_game_app_package_active_default", ApplicationIdentifierColumn, "is_default = true AND is_deleted = false"),
    };

    /// <summary>按实体建表并落成约束；整体在一个事务内完成，失败全部回滚。</summary>
    /// <param name="config">主库连接配置。PostgreSQL 数据库须已存在；SQLite 文件的父目录不存在时自动创建。</param>
    public static void EnsureReady(ConnectionConfig config)
    {
        using (var db = OpenMaintenanceConnection(config))
        {
            using (Acquire(db))
            {
                db.Ado.BeginTran(IsolationLevel.Serializable);
                try
                {
                    foreach (var type in typeof(ApplicationEntity).Assembly.GetTypes()
                                 .Where(type => type.IsClass && !type.IsAbstract && type.IsDefined(typeof(SugarTable), false)))
                        { db.CodeFirst.InitTables(type); }
                    InstallIntegrityConstraints(db);
                    ApplicationReferences.Ensure(db);
                    db.Ado.CommitTran();
                }
                catch { db.Ado.RollbackTran(); throw; }
            }
        }
    }

    /// <summary>
    /// 落成 CodeFirst 无法表达的完整性约束：应用归属非空与正值检查、事件/文件/作业范围检查、
    /// 有效记录部分唯一索引与 PostgreSQL 授权代次触发器。只处理已建表，可重复执行。
    /// </summary>
    public static void InstallIntegrityConstraints(ISqlSugarClient db)
    {
        foreach (var type in ApplicationOwnedEntities.DirectEntityTypes
                     .Concat(new[] { typeof(GameAppPlayerProfileEntity), typeof(ApplicationMemberEntity) })
                     .Where(type => !ApplicationOwnedEntities.AuditEntityTypes.Contains(type)))
        {
            var table = Table(db, type);
            if (!Exists(db, table)) { continue; }
            SetNotNull(db, table, ApplicationIdentifierColumn);
            AddCheck(db, table, "ownership_application", "application_id > 0");
        }
        var profileTable = Table(db, typeof(GameAppPlayerProfileEntity));
        if (Exists(db, profileTable))
        {
            SetNotNull(db, profileTable, UserIdentifierColumn);
            AddCheck(db, profileTable, "profile_user", "user_id > 0");
        }
        foreach (var type in ApplicationOwnedEntities.AuditEntityTypes)
        {
            var table = Table(db, type);
            if (Exists(db, table)) { AddCheck(db, table, "ownership_scope", AuditCheckExpression(type)); }
        }
        foreach (var type in MixedEntityTypes)
        {
            var table = Table(db, type);
            if (Exists(db, table)) { AddCheck(db, table, "ownership_scope", MixedCheckExpression(type)); }
        }
        var bindingTable = Table(db, typeof(GamePurchaseWeChatBindingEntity));
        if (Exists(db, bindingTable)) { AddCheck(db, bindingTable, "binding_scope", "application_id > 0 AND user_id > 0"); }
        foreach (var index in ActiveIndexes)
            { EnsureActiveUniqueIndex(db, index.Type, index.Name, index.Key, index.Predicate); }
        AuthorizationRevisionSchema.Install(db);
    }

    /// <summary>创建不带业务过滤器与审计回调的独占维护连接，连接由调用方释放。</summary>
    public static SqlSugarClient OpenMaintenanceConnection(ConnectionConfig source)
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
    private static IDisposable Acquire(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            if (!Convert.ToBoolean(db.Ado.GetScalar($"SELECT pg_try_advisory_lock({LockKey})")))
                { throw new InvalidOperationException("另一个宿主正在初始化数据库。"); }
        }
        else { if (db.CurrentConnectionConfig.DbType == DbType.Sqlite)
            { db.Ado.ExecuteCommand("PRAGMA busy_timeout=5000"); } }
        return new Lease(db);
    }

    /// <summary>有效记录唯一约束；存量冲突须先由维护者核对，不会自动挑选或删除记录。</summary>
    private static void EnsureActiveUniqueIndex(ISqlSugarClient db, Type type, string name, string key, string predicate)
    {
        var table = Table(db, type);
        if ((!IsPostgres(db) && !IsSqlite(db)) || !Exists(db, table)) { return; }
        var target = Q(db, table);
        if (db.Ado.GetInt($"SELECT COUNT(*) FROM (SELECT {key} FROM {target} WHERE {predicate} GROUP BY {key} HAVING COUNT(*) > 1) duplicates") > 0)
            { throw new InvalidOperationException($"存量记录重复，无法创建唯一索引 {name}。"); }
        db.Ado.ExecuteCommand($"CREATE UNIQUE INDEX IF NOT EXISTS {Q(db, name)} ON {target} ({key}) WHERE {predicate}");
    }

    private static void SetNotNull(ISqlSugarClient db, string table, string name)
    {
        if (IsPostgres(db))
            { db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ALTER COLUMN {Q(db, name)} SET NOT NULL, ALTER COLUMN {Q(db, name)} DROP DEFAULT"); }
        else { if (IsSqlite(db)) { SetSqliteNotNull(db, table, name); }
        else
        {
            var column = db.DbMaintenance.GetColumnInfosByTableName(table, false).Single(column => column.DbColumnName == name);
            if (column.IsNullable)
            {
                column.IsNullable = false;
                db.DbMaintenance.UpdateColumn(table, column);
            }
        } }
    }

    private static void SetSqliteNotNull(ISqlSugarClient db, string table, string name)
    {
        var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
        if (!columns.Single(column => column.DbColumnName == name).IsNullable) { return; }
        var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
        var pattern = "(?i)([\\\"`\\[]?" + System.Text.RegularExpressions.Regex.Escape(name) + "[\\\"`\\]]?\\s+\\w+(?:\\([^)]*\\))?)(?:\\s+NULL\\b)?";
        var updated = System.Text.RegularExpressions.Regex.Replace(sql, pattern, match => match.Groups[1].Value + " NOT NULL");
        RebuildSqlite(db, table, updated);
    }

    private static void RebuildSqlite(ISqlSugarClient db, string table, string createSql)
    {
        var temporary = "integrity_rebuild_" + table;
        var schema = db.Ado.GetDataTable("SELECT sql FROM sqlite_master WHERE tbl_name=@name AND type IN ('index','trigger') AND sql IS NOT NULL", new SugarParameter("@name", table));
        var definitionStart = createSql.IndexOf('(');
        db.Ado.ExecuteCommand($"CREATE TABLE {Q(db, temporary)} " + createSql[definitionStart..]);
        var columnNames = string.Join(",", db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => Q(db, column.DbColumnName)));
        db.Ado.ExecuteCommand($"INSERT INTO {Q(db, temporary)} ({columnNames}) SELECT {columnNames} FROM {Q(db, table)}");
        db.Ado.ExecuteCommand($"DROP TABLE {Q(db, table)}");
        db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, temporary)} RENAME TO {Q(db, table)}");
        foreach (System.Data.DataRow item in schema.Rows) { db.Ado.ExecuteCommand((string)item["sql"]); }
    }

    private static void AddCheck(ISqlSugarClient db, string table, string suffix, string expression)
    {
        var name = CheckName(table, suffix);
        if (IsPostgres(db))
        {
            if (db.Ado.GetInt("SELECT COUNT(*) FROM pg_constraint WHERE conrelid=to_regclass(@table) AND conname=@name", new SugarParameter("@table", table), new SugarParameter("@name", name)) == 0)
                { db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ADD CONSTRAINT {Q(db, name)} CHECK ({expression})"); }
        }
        else { if (IsSqlite(db))
        {
            var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
            if (!sql.Contains(Q(db, name), StringComparison.Ordinal))
            {
                var closer = sql.LastIndexOf(')');
                RebuildSqlite(db, table, sql.Insert(closer, $", CONSTRAINT {Q(db, name)} CHECK ({expression})"));
            }
        } }
    }

    private static string AuditCheckExpression(Type type) => ApplicationOwnedEntities.DirectEntityTypes.Contains(type)
        ? "event_scope IS NOT NULL AND ((event_scope = 'Unknown' AND application_id IS NULL) OR (event_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
        : "event_scope IS NOT NULL AND (event_scope = 'Unknown' OR event_scope = 'Global') AND application_id IS NULL";

    private static string MixedCheckExpression(Type type) => type == typeof(FileEntity)
        ? "file_scope IS NOT NULL AND (((file_scope = 'Unknown' OR file_scope = 'Platform') AND application_id IS NULL) OR (file_scope = 'Self' AND application_id IS NULL AND owner_user_id IS NOT NULL AND owner_user_id > 0) OR (file_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
        : "job_scope IS NOT NULL AND (((job_scope = 'Unknown' OR job_scope = 'Platform') AND application_id IS NULL) OR (job_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0))";

    private static string CheckName(string table, string suffix) => "ck_own_" + table + (suffix == "ownership_application" ? "_app" : suffix == "profile_user" ? "_user" : suffix);

    /// <summary>确保 SQLite 连接串中 DataSource 指向文件的父目录存在。</summary>
    private static void EnsureSqliteDataDirectory(string connectionString)
    {
        foreach (var segment in connectionString.Split(';'))
        {
            var separatorIndex = segment.IndexOf('=');
            if (separatorIndex <= 0) { continue; }

            var key = segment[..separatorIndex].Trim();
            if (!string.Equals(key, "DataSource", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "Data Source", StringComparison.OrdinalIgnoreCase)) { continue; }

            var dataSource = segment[(separatorIndex + 1)..].Trim();
            if (dataSource.Contains(":memory:")) { return; }

            var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
            if (!string.IsNullOrEmpty(directory)) { Directory.CreateDirectory(directory); }

            return;
        }
    }

    // DDL 读取当前连接的实际映射，不使用进程级实体缓存。
    private static string Table(ISqlSugarClient db, Type type) => db.EntityMaintenance.GetEntityInfoNoCache(type).DbTableName;
    private static bool Exists(ISqlSugarClient db, string table) => db.DbMaintenance.IsAnyTable(table, false);
    private static bool IsPostgres(ISqlSugarClient db) => db.CurrentConnectionConfig.DbType == DbType.PostgreSQL;
    private static bool IsSqlite(ISqlSugarClient db) => db.CurrentConnectionConfig.DbType == DbType.Sqlite;
    private static string Q(ISqlSugarClient db, string name) => db.Queryable<ApplicationEntity>().SqlBuilder.GetTranslationTableName(name);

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
