using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>PostgreSQL 授权代次。数据库触发器与授权写入同事务提交，回滚不推进代次。宿主仅需读取单例行。</summary>
public static class AuthorizationRevisionSchema
{
    public const string ReadSql = "SELECT revision FROM application_authorization_revision WHERE id = 1";
    private const string Trigger = "advance_authorization_revision";
    private static readonly string[] Tables = {
        "application_entity", "application_member_entity", "user_entity", "system_user_entity", "user_role_entity",
        "role_entity", "role_menu_entity", "global_menu_entity", "global_menu_endpoint_entity", "global_api_endpoint_entity"
    };

    /// <summary>启动与验收只读核验代次行及所有已建授权表的触发器，缺失时交由维护升级修复。</summary>
    internal static IEnumerable<string> Missing(ISqlSugarClient db)
    {
        if (!db.DbMaintenance.IsAnyTable("application_authorization_revision", false)
            || db.Ado.GetInt("SELECT count(*) FROM application_authorization_revision WHERE id=1 AND revision>0") != 1)
            { yield return "application_authorization_revision"; }
        foreach (var table in Tables)
            { if (db.DbMaintenance.IsAnyTable(table, false) && !HasTrigger(db, table))
                { yield return table; } }
    }

    private static bool HasTrigger(ISqlSugarClient db, string table) =>
        db.Ado.GetInt("SELECT COUNT(*) FROM pg_trigger WHERE tgrelid=to_regclass(@table) AND tgname=@trigger AND tgenabled IN ('O','A') AND tgfoid=to_regprocedure('advance_authorization_revision()')",
            new { table, trigger = Trigger }) == 1;

    /// <summary>新装和已有 PostgreSQL 升级使用相同的触发器。完整账号表只监听授权列；旧结构缺列时监听所有更新，保证后续补列也能触发复验。重复安装保持代次不变。</summary>
    public static bool Install(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL) { return false; }
        var installed = db.Ado.GetInt("SELECT COUNT(*) FROM pg_class WHERE oid = to_regclass('application_authorization_revision')") == 1;
        if (!installed)
        {
            db.Ado.ExecuteCommand("CREATE TABLE application_authorization_revision (id smallint PRIMARY KEY CHECK (id=1), revision bigint NOT NULL); INSERT INTO application_authorization_revision VALUES (1,1)");
            db.Ado.ExecuteCommand("CREATE FUNCTION advance_authorization_revision() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN UPDATE application_authorization_revision SET revision=revision+1 WHERE id=1; RETURN NULL; END $$");
        }
        var changed = !installed;
        foreach (var table in Tables)
        {
            if (!db.DbMaintenance.IsAnyTable(table, false)) { continue; }
            if (HasTrigger(db, table)) { continue; }
            var update = "UPDATE";
            if (table is "user_entity" or "system_user_entity")
            {
                var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => column.DbColumnName).ToHashSet();
                if (columns.IsSupersetOf(new[] { "is_deleted", "is_enabled", "account_type" }))
                    { update = "UPDATE OF is_deleted, is_enabled, account_type"; }
            }
            db.Ado.ExecuteCommand($"CREATE OR REPLACE TRIGGER {Trigger} AFTER INSERT OR {update} OR DELETE OR TRUNCATE ON {table} FOR EACH STATEMENT EXECUTE FUNCTION advance_authorization_revision()");
            db.Ado.ExecuteCommand($"ALTER TABLE {table} ENABLE TRIGGER {Trigger}");
            changed = true;
        }
        return changed;
    }
}
