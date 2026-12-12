using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Core.Service.Role;

/// <summary>
/// 菜单动作归属服务：按端点的授权归属推导每个菜单（含页面、目录）属于平台动作还是应用动作，并校验角色用途与菜单集合是否匹配。
/// </summary>
/// <remarks>
/// Menu action scope service: derives from endpoint authorization whether each menu (including pages and directories) is a platform action or an application action, and verifies that a role usage matches a menu set.
/// <para>应用隔离启用后才强制校验：尚未创建任何应用时系统按单应用运行，存量角色的混合授权维持既有行为，由存量迁移负责拆分。</para>
/// </remarks>
public class MenuActionScopeService
{
    private readonly SqlSugarRepository<GlobalApiEndpointEntity> _endpoints;
    private readonly SqlSugarRepository<GlobalMenuEndpointEntity> _bindings;
    private readonly SqlSugarRepository<GlobalMenuEntity> _menus;
    private readonly SqlSugarRepository<ApplicationEntity> _applications;

    public MenuActionScopeService(ISqlSugarClient sqlSugarClient)
    {
        _endpoints = new SqlSugarRepository<GlobalApiEndpointEntity>(sqlSugarClient);
        _bindings = new SqlSugarRepository<GlobalMenuEndpointEntity>(sqlSugarClient);
        _menus = new SqlSugarRepository<GlobalMenuEntity>(sqlSugarClient);
        _applications = new SqlSugarRepository<ApplicationEntity>(sqlSugarClient);
    }

    /// <summary>
    /// 校验角色用途与菜单集合是否匹配。平台角色不得含应用动作，应用角色模板不得含平台动作；任一冲突即整批拒绝。
    /// </summary>
    /// <remarks>
    /// Verifies that a role usage matches a menu set. A platform role must not contain application actions and an application role template must not contain platform actions; any conflict rejects the whole set.
    /// </remarks>
    /// <param name="usage">角色用途 / Role usage</param>
    /// <param name="menuIds">待授予的菜单Id集合 / Menu ids to be granted</param>
    /// <returns>异步任务 / Async task</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">菜单集合与角色用途冲突时抛出 / Thrown when the menu set conflicts with the role usage</exception>
    public async Task EnsureRoleUsageAllowsAsync(RoleUsageEnum usage, IReadOnlyCollection<long> menuIds)
    {
        if (menuIds.Count == 0 || !await _applications.AsQueryable().AnyAsync())
        {
            return;
        }

        var forbidden = usage == RoleUsageEnum.Platform
            ? await CollectScopeAsync(isApplicationScope: true)
            : await CollectScopeAsync(isApplicationScope: false);
        if (menuIds.Any(forbidden.Contains))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized);
        }
    }

    /// <summary>读取角色定义时剔除与用途冲突的历史授权；模板定义不代表任何账号已获应用权限。</summary>
    public async Task<List<long>> FilterRoleMenuIdsAsync(RoleUsageEnum usage, List<long> menuIds)
    {
        var forbidden = await CollectScopeAsync(usage == RoleUsageEnum.Platform);
        return menuIds.Where(id => !forbidden.Contains(id)).ToList();
    }

    /// <summary>
    /// 推导菜单归属集合。按钮按其绑定端点的归属判定，页面与目录只要包含某归属的按钮即归入该归属。
    /// </summary>
    private async Task<HashSet<long>> CollectScopeAsync(bool isApplicationScope)
    {
        // 公开端点与仅需登录的端点不属于任何授权动作，不参与归类。
        var endpoints = await _endpoints.AsQueryable()
                                      .Where(endpoint => endpoint.IsEnabled == true && endpoint.IsPublic == false && endpoint.IsAuthenticatedOnly == false)
                                      .Select(endpoint => new { endpoint.Id, endpoint.IsPlatformScoped, })
                                      .ToListAsync();
        var endpointById = endpoints.ToDictionary(endpoint => endpoint.Id);
        var bindings = await _bindings.AsQueryable()
                                    .Where(binding => endpointById.Keys.Contains(binding.EndpointId))
                                    .Select(binding => new { binding.MenuId, binding.EndpointId, })
                                    .ToListAsync();

        var menus = await _menus.AsQueryable().Select(menu => new { menu.Id, menu.Pid, menu.Type, }).ToListAsync();
        var parentIdById = menus.ToDictionary(menu => menu.Id, menu => menu.Pid);

        // 关键逻辑：先归按钮，再沿父链上溯，保证“含应用按钮的页面/目录”不会混入平台角色。
        var scopedMenuIds = new HashSet<long>();
        foreach (var menuGroup in bindings.GroupBy(binding => binding.MenuId))
        {
            var endpointScopes = menuGroup.Select(binding => endpointById[binding.EndpointId].IsPlatformScoped).ToList();
            var isApplication = endpointScopes.Any(isPlatform => !isPlatform);
            if (isApplication == isApplicationScope)
            {
                AddWithParents(menuGroup.Key, parentIdById, scopedMenuIds);
            }
        }
        // 导航目录可以容纳两种独立子页，本身不授予任一动作；禁止把共享父目录当成跨域动作。
        scopedMenuIds.ExceptWith(menus.Where(menu => menu.Type == MenuTypeEnum.Dir).Select(menu => menu.Id));

        return scopedMenuIds;
    }

    private static void AddWithParents(long menuId, IReadOnlyDictionary<long, long> parentIdById, HashSet<long> target)
    {
        long current = menuId;
        while (current != 0 && target.Add(current) && parentIdById.TryGetValue(current, out current))
        {
        }
    }
}
