using GameFrameX.Entity.Global;
using SqlSugar;

namespace GameFrameX.Core.Authorization;

/// <summary>
/// 请求前复核共用的端点与有效绑定读取。查询时机与事务可见性由调用方决定：本类只在被调用时读库，不缓存、不写库，
/// 也不用启动期缓存替代写前复核。
/// </summary>
public static class EndpointBindingReader
{
    /// <summary>
    /// 按 HTTP 方法与规范路由取唯一端点行。始终清除全局过滤器后按策略显式判定软删状态；
    /// 启用与孤儿标志各入口口径一致，在此固定。
    /// </summary>
    /// <param name="database">与当前写入或请求相同的主库客户端。</param>
    /// <param name="httpMethod">HTTP 方法，内部归一为大写。</param>
    /// <param name="routePath">路由，内部归一为规范形式。</param>
    /// <param name="rowPolicy">端点行策略。</param>
    /// <param name="platformScoped">要求端点的平台级标志为该值；为 null 时不限制。</param>
    /// <param name="requireProtected">为 true 时只接受既非公开、也非仅需登录的端点。</param>
    public static async Task<GlobalApiEndpointEntity?> FindEndpointAsync(ISqlSugarClient database, string httpMethod, string routePath, EndpointRowPolicy rowPolicy,
        bool? platformScoped = null, bool requireProtected = false)
    {
        var method = ApiEndpointIdentity.NormalizeHttpMethod(httpMethod);
        var path = ApiEndpointIdentity.NormalizeRoutePath(routePath);
        var requireLive = rowPolicy == EndpointRowPolicy.RequireNotSoftDeleted;
        return await database.Queryable<GlobalApiEndpointEntity>().ClearFilter()
            .Where(row => row.HttpMethod == method && row.RoutePath == path && row.IsEnabled == true && row.IsOrphan == false
                          && (!requireLive || row.IsDeleted == false)
                          && (platformScoped == null || row.IsPlatformScoped == platformScoped.Value)
                          && (!requireProtected || (row.IsPublic == false && row.IsAuthenticatedOnly == false)))
            .FirstAsync();
    }

    /// <summary>
    /// 读取一个端点的绑定按钮集合。不主动清除全局过滤器：是否计入软删绑定由策略与当前连接的过滤器状态共同决定。
    /// </summary>
    /// <param name="database">与当前请求相同的主库客户端。</param>
    /// <param name="endpointId">端点行标识。</param>
    /// <param name="policy">绑定行策略。</param>
    public static async Task<HashSet<long>> ReadBoundMenuIdsAsync(ISqlSugarClient database, long endpointId, BindingRowPolicy policy)
    {
        switch (policy)
        {
            case BindingRowPolicy.ExcludeSoftDeleted:
                var explicitLive = await database.Queryable<GlobalMenuEndpointEntity>()
                    .Where(binding => binding.EndpointId == endpointId && binding.IsDeleted == false)
                    .Select(binding => binding.MenuId).ToListAsync();
                return explicitLive.ToHashSet();

            case BindingRowPolicy.DeferToQueryFilter:
                var deferred = await database.Queryable<GlobalMenuEndpointEntity>()
                    .Where(binding => binding.EndpointId == endpointId)
                    .Select(binding => binding.MenuId).ToListAsync();
                return deferred.ToHashSet();

            case BindingRowPolicy.RequireLiveMenu:
                var live = await database.Queryable<GlobalMenuEndpointEntity>()
                    .InnerJoin<GlobalMenuEntity>((binding, menu) => binding.MenuId == menu.Id)
                    .Where((binding, menu) => binding.EndpointId == endpointId && binding.IsDeleted == false
                                                            && menu.IsDeleted == false && menu.IsEnabled == true)
                    .Select((binding, menu) => binding.MenuId).ToListAsync();
                return live.ToHashSet();

            default:
                throw new ArgumentOutOfRangeException(nameof(policy), policy, null);
        }
    }
}
