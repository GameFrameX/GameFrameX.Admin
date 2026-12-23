using GameFrameX.Entity.Global;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>维护前只读检查平台菜单列，避免把缺失的权限元数据按默认值推断为业务授权。</summary>
public static class OwnershipMigrationPlatformBaseline
{
    /// <summary>按当前 ORM 映射逐列报告旧菜单结构差异；不补列、不改菜单，也不创建缺失的菜单表。</summary>
    public static OwnershipMigrationResult Inspect(ISqlSugarClient db)
    {
        var result = new OwnershipMigrationResult();
        var entity = db.EntityMaintenance.GetEntityInfo<GlobalMenuEntity>();
        if (!OwnershipMigrationDatabaseGate.Tables(db).Contains(entity.DbTableName, StringComparer.OrdinalIgnoreCase))
            { return result; }
        var columns = db.DbMaintenance.GetColumnInfosByTableName(entity.DbTableName, false)
            .Select(column => column.DbColumnName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var column in entity.Columns.Where(column => !column.IsIgnore && !columns.Contains(column.DbColumnName)))
            { result.Differences.Add(new(entity.DbTableName, column.DbColumnName, "PLATFORM_COLUMN_MISSING",
                "旧平台菜单缺少标准列；请根据对应版本备份核对并升级平台元数据后重跑维护，禁止按默认值推断权限。")); }
        return result;
    }
}
