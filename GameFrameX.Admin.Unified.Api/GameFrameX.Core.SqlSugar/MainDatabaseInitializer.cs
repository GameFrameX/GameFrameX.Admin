using System.Data;
using System.Linq.Expressions;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;
using DbType = SqlSugar.DbType;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 主库启动初始化：按实体 CodeFirst 建表并落成完整性约束，可重复执行；Web / Client / Hub 三宿主共用。
/// 多实例同时启动时不使用任何数据库锁：各宿主在同一事务内执行幂等的建表与约束安装，与并发初始化冲突时回滚后重试。
/// </summary>
public static class MainDatabaseInitializer
{
    /// <summary>与并发初始化冲突时的最多尝试次数（含首次）。</summary>
    private const int MaxAttempts = 3;

    /// <summary>PostgreSQL 并发建表、建索引或建约束时暴露的瞬时冲突 SQLSTATE：序列化失败、死锁、同名表/列/对象已存在、唯一冲突。</summary>
    private static readonly HashSet<string> ConcurrentStates = new(StringComparer.Ordinal) { "40001", "40P01", "42P07", "42701", "42710", "23505" };

    private const string ApplicationIdentifierColumn = "application_id";
    private const string UserIdentifierColumn = "user_id";

    /// <summary>同一列按范围取值表达平台或应用归属的混合表。</summary>
    private static readonly Type[] MixedEntityTypes = { typeof(FileEntity), typeof(SystemJobDetailEntity) };

    /// <summary>按实体建表并落成约束；整体在一个事务内完成，失败全部回滚。与另一宿主的并发初始化冲突时等待后重试。</summary>
    /// <param name="config">主库连接配置。PostgreSQL 数据库须已存在；SQLite 文件的父目录不存在时自动创建。</param>
    public static void EnsureReady(ConnectionConfig config)
    {
        for (var attempt = 1;; attempt++)
            try
            {
                using (var db = OpenMaintenanceConnection(config))
                {
                    db.Ado.BeginTran(IsolationLevel.Serializable);
                    try
                    {
                        // TODO(GamePlayerMigration): 随旧表结构迁移移除此调用，保留下方 CodeFirst 建表流程。
                        GamePlayerSchemaMigration.Apply(db);
                        RenameWeChatApplicationColumns(db);
                        foreach (var type in typeof(ApplicationEntity).Assembly.GetTypes()
                                     .Where(type => type.IsClass && !type.IsAbstract && type.IsDefined(typeof(SugarTable), false)))
                            db.CodeFirst.InitTables(type);

                        // TODO(GamePlayerMigration): 随历史快照迁移移除此调用，保留后续约束初始化。
                        GamePlayerSnapshotMigration.Apply(db);
                        EnsureAdvertisementRewardKeys(db);
                        InstallIntegrityConstraints(db);
                        ApplicationReferences.Ensure(db);
                        db.Ado.CommitTran();
                    }
                    catch
                    {
                        db.Ado.RollbackTran();
                        throw;
                    }
                }

                return;
            }
            catch (Exception exception) when (attempt < MaxAttempts && IsConcurrentInitializationConflict(exception))
            {
                // 另一宿主正在同时初始化：待其提交后，本轮幂等安装只会看到已就绪的状态。
                Thread.Sleep(attempt * 200);
            }
    }

    /// <summary>在 CodeFirst 补列前原地改名，保留微信凭据和唯一索引。新旧列同时存在时让事务失败，避免覆盖数据。</summary>
    private static void RenameWeChatApplicationColumns(ISqlSugarClient database)
    {
        if (database.CurrentConnectionConfig.DbType != DbType.PostgreSQL) return;

        void Rename<TEntity>(string previousName, string propertyName)
        {
            var entity = database.EntityMaintenance.GetEntityInfoNoCache(typeof(TEntity));
            var table = entity.DbTableName;
            var currentName = entity.Columns.Single(column => column.PropertyName == propertyName).DbColumnName;
            if (database.Ado.GetInt(@"SELECT COUNT(*) FROM information_schema.columns
                WHERE table_schema = current_schema() AND table_name = @table AND column_name = @previousName",
                    new SugarParameter("@table", table), new SugarParameter("@previousName", previousName)) != 0)
                database.Ado.ExecuteCommand($"ALTER TABLE {Q(database, table)} RENAME COLUMN {Q(database, previousName)} TO {Q(database, currentName)}");
        }

        const string previousApplicationColumn = "app_id"; // c406-keep（微信旧表列名，仅用于升级）
        Rename<GameWeChatMiniGameSessionEntity>(previousApplicationColumn, nameof(GameWeChatMiniGameSessionEntity.WeChatApplicationId));
        Rename<GameWeChatMiniGameBindingEntity>("we_chat_app_id", nameof(GameWeChatMiniGameBindingEntity.WeChatApplicationId)); // c406-keep（微信绑定旧列，仅用于升级）
        Rename<SystemWechatPayEntity>(previousApplicationColumn, nameof(SystemWechatPayEntity.ApplicationId));
        Rename<SystemWechatPayEntity>("sub_app_id", nameof(SystemWechatPayEntity.SubApplicationId)); // c406-keep（微信子商户旧列，仅用于升级）
    }

    /// <summary>另一宿主并发初始化时暴露的瞬时冲突：PostgreSQL 的序列化失败、死锁、同名对象已存在与唯一冲突，SQLite 的库被占用或对象已存在。</summary>
    private static bool IsConcurrentInitializationConflict(Exception exception)
    {
        for (var current = exception; current != null; current = current.InnerException!)
        {
            if (current is Npgsql.PostgresException { SqlState: var state } && ConcurrentStates.Contains(state)) return true;
            if (current is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 5 or 6 }) return true;
            if (current is not Npgsql.PostgresException
                && (current.Message.Contains("database is locked", StringComparison.OrdinalIgnoreCase)
                    || current.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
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
            if (!Exists(db, table)) continue;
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
            if (Exists(db, table)) AddCheck(db, table, "ownership_scope", AuditCheckExpression(type));
        }

        foreach (var type in MixedEntityTypes)
        {
            var table = Table(db, type);
            if (Exists(db, table)) AddCheck(db, table, "ownership_scope", MixedCheckExpression(type));
        }

        var bindingTable = Table(db, typeof(GameWeChatMiniGameBindingEntity));
        if (Exists(db, bindingTable)) AddCheck(db, bindingTable, "binding_scope", "application_id > 0 AND user_id > 0");
        EnsureActiveUniqueIndex<ApplicationEntity>(db, "ux_application_active_name", row => row.Name, row => row.IsDeleted == false, "is_deleted = false");
        EnsureActiveUniqueIndex<GameAppPackageEntity>(db, "ux_game_app_package_active_default", row => row.ApplicationId,
            row => row.IsDefault == true && row.IsDeleted == false, "is_default = true AND is_deleted = false");
        // 授权代次表随完整性约束一并保证存在：直接调用本方法的测试库可能没有跑过完整的实体建表。
        db.CodeFirst.InitTables(typeof(SystemAuthorizationRevisionEntity));
        AddCheck(db, Table(db, typeof(SystemAuthorizationRevisionEntity)), "singleton", "id = 1");
        AuthorizationRevisionSchema.Install(db);
    }

    /// <summary>创建不带业务过滤器与审计回调的独占维护连接，连接由调用方释放。</summary>
    public static SqlSugarClient OpenMaintenanceConnection(ConnectionConfig source)
    {
        var config = new ConnectionConfig { ConfigId = "main", DbType = source.DbType, ConnectionString = source.ConnectionString };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        config.IsAutoCloseConnection = false;
        if (config.DbType == DbType.Sqlite) EnsureSqliteDataDirectory(config.ConnectionString);
        var db = new SqlSugarClient(config);
        db.Ado.Open();
        return db;
    }

    /// <summary>有效记录唯一约束：先以实体查询核对存量重复（存量冲突须先由维护者核对，不会自动挑选或删除记录），再创建部分唯一索引。
    /// 索引谓词以 SQL 片段声明：SqlSugar 无法用特性或 lambda 表达带 WHERE 的索引，该片段须与 <paramref name="predicate"/> 保持一致。</summary>
    private static void EnsureActiveUniqueIndex<TEntity>(ISqlSugarClient db, string name, Expression<Func<TEntity, object>> key,
        Expression<Func<TEntity, bool>> predicate, string predicateSql) where TEntity : EntityBase, new()
    {
        var table = Table(db, typeof(TEntity));
        if ((!IsPostgres(db) && !IsSqlite(db)) || !Exists(db, table)) return;
        if (db.Queryable<TEntity>().ClearFilter().Where(predicate).GroupBy(key).Having(row => SqlFunc.AggregateCount(row.Id) > 1).Count() > 0) throw new InvalidOperationException($"存量记录重复，无法创建唯一索引 {name}。");
        var keyMember = key.Body is UnaryExpression unary ? (MemberExpression)unary.Operand : (MemberExpression)key.Body;
        var keyColumn = db.EntityMaintenance.GetEntityInfoNoCache(typeof(TEntity)).Columns.Single(column => column.PropertyName == keyMember.Member.Name).DbColumnName;
        db.Ado.ExecuteCommand($"CREATE UNIQUE INDEX IF NOT EXISTS {Q(db, name)} ON {Q(db, table)} ({Q(db, keyColumn)}) WHERE {predicateSql}");
    }

    private static void SetNotNull(ISqlSugarClient db, string table, string name)
    {
        if (IsPostgres(db))
        {
            db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ALTER COLUMN {Q(db, name)} SET NOT NULL, ALTER COLUMN {Q(db, name)} DROP DEFAULT");
        }
        else
        {
            if (IsSqlite(db))
            {
                SetSqliteNotNull(db, table, name);
            }
            else
            {
                var column = db.DbMaintenance.GetColumnInfosByTableName(table, false).Single(column => column.DbColumnName == name);
                if (column.IsNullable)
                {
                    column.IsNullable = false;
                    db.DbMaintenance.UpdateColumn(table, column);
                }
            }
        }
    }

    private static void SetSqliteNotNull(ISqlSugarClient db, string table, string name)
    {
        var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
        if (!columns.Single(column => column.DbColumnName == name).IsNullable) return;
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
        foreach (DataRow item in schema.Rows) db.Ado.ExecuteCommand((string)item["sql"]);
    }

    /// <summary>在初始化事务内升级广告账本。约束是完成标记，重复键、缺少归属或未知格式均阻止升级。</summary>
    public static void EnsureAdvertisementRewardKeys(ISqlSugarClient database)
    {
        if (!IsPostgres(database)) return;

        var table = Table(database, typeof(GameAdvertisementRewardEntity));
        const string suffix = "_package_key";
        var name = CheckName(table, suffix);
        if (database.Ado.GetInt("SELECT COUNT(*) FROM pg_constraint WHERE conrelid=to_regclass(@table) AND conname=@name AND convalidated",
                new SugarParameter("@table", table), new SugarParameter("@name", name)) > 0)
            return;

        // 保留交易号原文（可能含冒号），只为可识别的旧键插入已有分包编号。唯一索引仲裁冲突。
        database.Ado.ExecuteCommand($"UPDATE {Q(database, table)} SET idempotency_key = 'adreward:' || package_id || ':' || substring(idempotency_key FROM 10) " +
                                    "WHERE package_id > 0 AND idempotency_key ~ '^adreward:(topon|admob|unityads|pangle):' " +
                                    "AND idempotency_key = 'adreward:' || split_part(idempotency_key, ':', 2) || ':' || transaction_id");
        const string providerKey = "CASE lower(replace(trim(provider), '_', '')) " +
                                   "WHEN 'googleadmob' THEN 'admob' WHEN 'admob' THEN 'admob' WHEN 'topon' THEN 'topon' " +
                                   "WHEN 'pangleglobal' THEN 'pangle' WHEN 'pangle' THEN 'pangle' WHEN 'unityads' THEN 'unityads' ELSE '' END";
        AddCheck(database, table, suffix, "package_id IS NOT NULL AND package_id > 0 AND idempotency_key IS NOT NULL " +
                                          "AND transaction_id IS NOT NULL AND transaction_id <> '' AND (" + providerKey + ") <> '' " +
                                          "AND idempotency_key = 'adreward:' || package_id || ':' || (" + providerKey + ") || ':' || transaction_id");
    }

    private static void AddCheck(ISqlSugarClient db, string table, string suffix, string expression)
    {
        var name = CheckName(table, suffix);
        if (IsPostgres(db))
        {
            if (db.Ado.GetInt("SELECT COUNT(*) FROM pg_constraint WHERE conrelid=to_regclass(@table) AND conname=@name", new SugarParameter("@table", table), new SugarParameter("@name", name)) == 0) db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ADD CONSTRAINT {Q(db, name)} CHECK ({expression})");
        }
        else
        {
            if (IsSqlite(db))
            {
                var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
                if (!sql.Contains(Q(db, name), StringComparison.Ordinal))
                {
                    var closer = sql.LastIndexOf(')');
                    RebuildSqlite(db, table, sql.Insert(closer, $", CONSTRAINT {Q(db, name)} CHECK ({expression})"));
                }
            }
        }
    }

    private static string AuditCheckExpression(Type type)
    {
        return ApplicationOwnedEntities.DirectEntityTypes.Contains(type)
            ? "event_scope IS NOT NULL AND ((event_scope = 'Unknown' AND application_id IS NULL) OR (event_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
            : "event_scope IS NOT NULL AND (event_scope = 'Unknown' OR event_scope = 'Global') AND application_id IS NULL";
    }

    private static string MixedCheckExpression(Type type)
    {
        return type == typeof(FileEntity)
            ? "file_scope IS NOT NULL AND (((file_scope = 'Unknown' OR file_scope = 'Platform') AND application_id IS NULL) OR (file_scope = 'Self' AND application_id IS NULL AND owner_user_id IS NOT NULL AND owner_user_id > 0) OR (file_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
            : "job_scope IS NOT NULL AND (((job_scope = 'Unknown' OR job_scope = 'Platform') AND application_id IS NULL) OR (job_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0))";
    }

    private static string CheckName(string table, string suffix)
    {
        return "ck_own_" + table + (suffix == "ownership_application" ? "_app" : suffix == "profile_user" ? "_user" : suffix);
    }

    /// <summary>确保 SQLite 连接串中 DataSource 指向文件的父目录存在。</summary>
    private static void EnsureSqliteDataDirectory(string connectionString)
    {
        foreach (var segment in connectionString.Split(';'))
        {
            var separatorIndex = segment.IndexOf('=');
            if (separatorIndex <= 0) continue;

            var key = segment[..separatorIndex].Trim();
            if (!string.Equals(key, "DataSource", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "Data Source", StringComparison.OrdinalIgnoreCase))
                continue;

            var dataSource = segment[(separatorIndex + 1)..].Trim();
            if (dataSource.Contains(":memory:")) return;

            var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            return;
        }
    }

    // DDL 读取当前连接的实际映射，不使用进程级实体缓存。
    private static string Table(ISqlSugarClient db, Type type)
    {
        return db.EntityMaintenance.GetEntityInfoNoCache(type).DbTableName;
    }

    private static bool Exists(ISqlSugarClient db, string table)
    {
        return db.DbMaintenance.IsAnyTable(table, false);
    }

    private static bool IsPostgres(ISqlSugarClient db)
    {
        return db.CurrentConnectionConfig.DbType == DbType.PostgreSQL;
    }

    private static bool IsSqlite(ISqlSugarClient db)
    {
        return db.CurrentConnectionConfig.DbType == DbType.Sqlite;
    }

    private static string Q(ISqlSugarClient db, string name)
    {
        return db.Queryable<ApplicationEntity>().SqlBuilder.GetTranslationTableName(name);
    }
}