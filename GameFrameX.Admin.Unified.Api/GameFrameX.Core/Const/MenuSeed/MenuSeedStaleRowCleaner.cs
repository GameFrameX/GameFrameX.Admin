using GameFrameX.Entity.Global;
using SqlSugar;

namespace GameFrameX.Core.Const.MenuSeed;

/// <summary>主库种子写入后移除已退役的菜单。权威主键缺席时保留同名的唯一记录。</summary>
public static class MenuSeedStaleRowCleaner
{
    public static IReadOnlyList<string> RemoveStaleRows(ISqlSugarClient db, IReadOnlyDictionary<string, long> seedIdsByKey)
    {
        var validRows = db.Queryable<GlobalMenuEntity>()
            .Where(u => u.IsDeleted == false)
            .ToList();

        var activeIds = validRows.Select(u => u.Id).ToHashSet();
        var staleRows = validRows
            .Where(u => IsEvolutionResidue(u, seedIdsByKey, activeIds))
            .ToList();
        if (staleRows.Count == 0)
        {
            return Array.Empty<string>();
        }

        var staleIds = staleRows.Select(u => u.Id).ToList();
        db.Updateable<GlobalMenuEntity>()
            .SetColumns(u => new GlobalMenuEntity { IsDeleted = true })
            .Where(u => staleIds.Contains(u.Id))
            .ExecuteCommand();

        return staleRows.Select(u => u.Key ?? string.Empty)
            .OrderBy(u => u, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 判定有效行是否为种子演化残留：Key 不在当前种子（旧 Key 残留），或 Key 命中种子但 Id 漂移
    /// 且种子权威 Id 行在场（同 Key 异 Id 重复行，权威行在场才清理，防误删唯一有效定义）。
    /// </summary>
    private static bool IsEvolutionResidue(GlobalMenuEntity row, IReadOnlyDictionary<string, long> seedIdsByKey, HashSet<long> activeIds)
    {
        var key = row.Key ?? string.Empty;
        if (!seedIdsByKey.TryGetValue(key, out var seedId))
        {
            return true;
        }

        return row.Id != seedId && activeIds.Contains(seedId);
    }
}