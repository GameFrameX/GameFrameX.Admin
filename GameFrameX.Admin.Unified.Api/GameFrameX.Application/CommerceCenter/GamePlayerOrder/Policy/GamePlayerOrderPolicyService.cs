using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

public sealed class GamePlayerOrderPolicyService : ITransientDependency
{
    private readonly ISqlSugarClient database;

    public GamePlayerOrderPolicyService(ISqlSugarClient database)
    {
        this.database = database;
    }

    /// <summary>
    /// 读取某区生效的协议策略：区服级优先，其次应用默认（区服为 0）。
    /// </summary>
    /// <remarks>
    /// Reads the effective protocol policy of an area: the area-level policy wins, then the application default (area 0).
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="areaId">区服主键 / Area primary key</param>
    /// <returns>生效策略；未发布返回 null / Effective policy, or null when none is published</returns>
    public async Task<GamePlayerOrderPolicyEntity?> FindEffectivePolicyAsync(long applicationId, long areaId)
    {
        var policies = await database.Queryable<GamePlayerOrderPolicyEntity>()
            .Where(policy => policy.ApplicationId == applicationId && (policy.AreaId == areaId || policy.AreaId == 0))
            .ToListAsync();
        return SelectEffectivePolicy(policies, areaId);
    }

    /// <summary>从同一应用的策略集合选择区服策略，未指定时使用应用默认值。</summary>
    public static GamePlayerOrderPolicyEntity? SelectEffectivePolicy(
        IReadOnlyList<GamePlayerOrderPolicyEntity> policies, long areaId)
    {
        return policies.FirstOrDefault(policy => policy.AreaId == areaId)
               ?? policies.FirstOrDefault(policy => policy.AreaId == 0);
    }
}