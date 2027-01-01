using System.Reflection;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 实体表名边界：单主库，归属由物理表名前缀决定。平台表以 <c>system_</c> 开头，全局定义表以 <c>global_</c> 开头，其余为无前缀的业务表。
/// </summary>
public static class SqlSugarEntityBoundary
{
    /// <summary>平台表物理前缀。</summary>
    public const string PlatformTablePrefix = "system_";

    /// <summary>全局定义表物理前缀。</summary>
    public const string GlobalTablePrefix = "global_";

    /// <summary>物理表名以平台前缀开头即为平台表。</summary>
    public static bool IsPlatformTable(Type entityType)
    {
        return BoundaryPrefix(entityType) == PlatformTablePrefix;
    }

    /// <summary>既无平台前缀也无全局前缀的实体属于业务表。</summary>
    public static bool IsBusinessTable(Type entityType)
    {
        return BoundaryPrefix(entityType).Length == 0;
    }

    /// <summary>物理表名：[SugarTable] 声明的表名或类型名，按驼峰转下划线。</summary>
    public static string GetPhysicalTableName(Type entityType, string currentTableName)
    {
        var sugarTable = entityType.GetCustomAttribute<SugarTable>();
        var tableName = !string.IsNullOrWhiteSpace(sugarTable?.TableName) ? sugarTable.TableName : currentTableName;
        return UtilMethods.ToUnderLine(tableName);
    }

    private static string BoundaryPrefix(Type entityType)
    {
        var physicalName = GetPhysicalTableName(entityType, entityType.Name);
        if (physicalName.StartsWith(PlatformTablePrefix, StringComparison.Ordinal))
        {
            return PlatformTablePrefix;
        }

        return physicalName.StartsWith(GlobalTablePrefix, StringComparison.Ordinal) ? GlobalTablePrefix : string.Empty;
    }
}