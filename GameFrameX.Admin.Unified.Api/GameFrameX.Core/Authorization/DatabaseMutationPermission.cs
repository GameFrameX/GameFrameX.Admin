using GameFrameX.Core.Const.MenuSeed;

namespace GameFrameX.Core.Authorization;

/// <summary>平台数据库写操作的固定路由与独立菜单键，列表权限不属于此集合。</summary>
public static class DatabaseMutationPermission
{
    private static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["api/systemdatabase/addtable"] = "systemDatabase:addTable",
        ["api/systemdatabase/updatetable"] = "systemDatabase:updateTable",
        ["api/systemdatabase/deletetable"] = "systemDatabase:deleteTable",
        ["api/systemdatabase/addcolumn"] = "systemDatabase:addColumn",
        ["api/systemdatabase/updatecolumn"] = "systemDatabase:updateColumn",
        ["api/systemdatabase/deletecolumn"] = "systemDatabase:deleteColumn"
    };

    private static readonly HashSet<long> Identifiers = Actions.Values.Select(StableSeedId.Menu).ToHashSet();

    public static string? ForRoute(string route)
    {
        return Actions.GetValueOrDefault(route);
    }

    public static bool IsRestricted(long identifier, string? key)
    {
        return Identifiers.Contains(identifier) || (key != null && Actions.Values.Contains(key));
    }
}