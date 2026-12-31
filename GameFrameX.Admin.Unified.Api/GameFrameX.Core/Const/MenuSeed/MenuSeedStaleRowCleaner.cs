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

        // 仅迁移同一端点的两个已知按钮。旧菜单清理后不会再次执行，保留原角色和授权记录主键。
        foreach (var previous in staleRows.Where(row => row.Key is "gamePenaltyEntity:add" or "gamePenaltyEntity:page"))
        {
            var targetKey = previous.Key == "gamePenaltyEntity:add" ? "gamePenalty:add" : "gamePenalty:page";
            var current = validRows.SingleOrDefault(row => row.Key == targetKey && row.Id == StableSeedId.Menu(targetKey));
            if (previous.Id != StableSeedId.Menu(previous.Key!) || previous.IsEnabled != true || current == null ||
                previous.Type != GameFrameX.Entity.Enum.MenuTypeEnum.Button || current.Type != previous.Type ||
                string.IsNullOrWhiteSpace(previous.Permission) || previous.Permission != current.Permission || previous.Pid != current.Pid)
            {
                continue;
            }

            var grantedRoles = db.Queryable<GameFrameX.Entity.Business.RoleMenuEntity>().Where(row => row.MenuId == current.Id)
                .Select(row => row.RoleId).ToList();
            db.Updateable<GameFrameX.Entity.Business.RoleMenuEntity>()
                .SetColumns(row => row.MenuId == current.Id)
                .Where(row => row.MenuId == previous.Id)
                .WhereIF(grantedRoles.Count != 0, row => !grantedRoles.Contains(row.RoleId))
                .ExecuteCommand();
        }

        var staleIds = staleRows.Select(u => u.Id).ToList();
        db.Updateable<GlobalMenuEntity>()
          .SetColumns(u => new GlobalMenuEntity { IsDeleted = true, })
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
