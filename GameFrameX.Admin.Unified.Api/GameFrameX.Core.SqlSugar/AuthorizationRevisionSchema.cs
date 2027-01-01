using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>PostgreSQL 授权代次。数据库触发器与授权写入同事务提交，回滚不推进代次。宿主仅需读取单例行。</summary>
public static class AuthorizationRevisionSchema
{
    private const string Trigger = "advance_authorization_revision";
    private const string Function = "advance_authorization_revision()";

    /// <summary>CodeFirst 无法声明触发器函数，按实体映射的物理表名逐次重建。</summary>
    private const string FunctionSql = "CREATE OR REPLACE FUNCTION advance_authorization_revision() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN UPDATE {0} SET revision=revision+1 WHERE id=1; RETURN NULL; END $$";

    private static readonly string[] Tables =
    {
        "application_entity", "application_member_entity", "user_entity", "system_user_entity", "user_role_entity",
        "role_entity", "role_menu_entity", "global_menu_entity", "global_menu_endpoint_entity", "global_api_endpoint_entity"
    };

    private static bool HasTrigger(ISqlSugarClient db, string table)
    {
        return db.Ado.GetInt("SELECT COUNT(*) FROM pg_trigger WHERE tgrelid=to_regclass(@table) AND tgname=@trigger AND tgenabled IN ('O','A') AND tgfoid=to_regprocedure('advance_authorization_revision()')",
            new { table, trigger = Trigger }) == 1;
    }

    private static string Q(ISqlSugarClient db, string name)
    {
        return db.Queryable<SystemAuthorizationRevisionEntity>().SqlBuilder.GetTranslationTableName(name);
    }

    /// <summary>账号表只监听授权列。重复安装保持代次不变。</summary>
    public static bool Install(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL)
        {
            return false;
        }

        // 表由实体建表维护（幂等），初始行由实体写入维护；函数按实体映射的物理表名重建。
        db.CodeFirst.InitTables(typeof(SystemAuthorizationRevisionEntity));
        var table = db.EntityMaintenance.GetEntityInfoNoCache(typeof(SystemAuthorizationRevisionEntity)).DbTableName;
        db.Ado.ExecuteCommand(string.Format(FunctionSql, Q(db, table)));
        var changed = !db.Queryable<SystemAuthorizationRevisionEntity>().Filter(null, true).Any(row => row.Id == 1);
        if (changed)
        {
            db.Insertable(new SystemAuthorizationRevisionEntity { Id = 1, Revision = 1 }).ExecuteCommand();
        }

        foreach (var target in Tables)
        {
            if (!db.DbMaintenance.IsAnyTable(target, false))
            {
                continue;
            }

            if (HasTrigger(db, target))
            {
                continue;
            }

            var update = target is "user_entity" or "system_user_entity"
                ? "UPDATE OF is_deleted, is_enabled, account_type"
                : "UPDATE";

            db.Ado.ExecuteCommand($"CREATE OR REPLACE TRIGGER {Trigger} AFTER INSERT OR {update} OR DELETE OR TRUNCATE ON {target} FOR EACH STATEMENT EXECUTE FUNCTION {Function}");
            db.Ado.ExecuteCommand($"ALTER TABLE {target} ENABLE TRIGGER {Trigger}");
            changed = true;
        }

        return changed;
    }
}