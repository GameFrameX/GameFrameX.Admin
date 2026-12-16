using GameFrameX.Entity.Global;

namespace GameFrameX.Core.Authorization;

/// <summary>
/// 目录构建的唯一入口：启动预热与请求期刷新共用同一纯函数，保证两条路径输出逐键等价。
/// 构建只消费端点行与绑定行，不查库；查库时机、事务可见性与缓存失效由调用方各自保留。
/// </summary>
public static class EndpointPermissionCatalog
{
    private static long _version;

    /// <summary>
    /// 从端点行与绑定行构建目录快照。只收录启用端点与未软删绑定；同一端点绑定的多个按钮取并集。
    /// </summary>
    /// <param name="endpoints">端点行，调用方按自己的时机查询。</param>
    /// <param name="bindings">绑定行，调用方按自己的时机查询。</param>
    public static EndpointPermissionSnapshot Build(IEnumerable<GlobalApiEndpointEntity> endpoints, IEnumerable<GlobalMenuEndpointEntity> bindings)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(bindings);
        var byEndpoint = new Dictionary<long, HashSet<long>>();
        foreach (var binding in bindings)
        {
            if (!byEndpoint.TryGetValue(binding.EndpointId, out var menus))
            {
                menus = new HashSet<long>();
                byEndpoint[binding.EndpointId] = menus;
            }

            menus.Add(binding.MenuId);
        }

        var map = new Dictionary<string, EndpointPermissionEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in endpoints)
        {
            var key = ApiEndpointIdentity.ToEndpointKey(endpoint.HttpMethod, endpoint.RoutePath);
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            byEndpoint.TryGetValue(endpoint.Id, out var bound);
            map[key] = new EndpointPermissionEntry
            {
                EndpointId = endpoint.Id,
                HttpMethod = ApiEndpointIdentity.NormalizeHttpMethod(endpoint.HttpMethod),
                RoutePath = endpoint.RoutePath,
                IsPublic = endpoint.IsPublic,
                IsAuthenticatedOnly = endpoint.IsAuthenticatedOnly,
                IsPlatformScoped = endpoint.IsPlatformScoped,
                BoundMenuIds = bound ?? new HashSet<long>(),
            };
        }

        return new EndpointPermissionSnapshot
        {
            Version = Interlocked.Increment(ref _version),
            BuiltAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Entries = map,
        };
    }
}
