using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Menu.Dto;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Service.Menu;

/// <summary>
/// 系统菜单服务
/// </summary>
[ApiDescriptionSettings(Order = 450)]
public class GlobalMenuService : IAdminApiController
{
    private readonly CurrentUserContext _currentUserContext;
    private readonly SqlSugarRepository<GlobalMenuEntity> _systemMenuRepository;
    private readonly SystemCacheService _systemCacheService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ISqlSugarClient _sqlSugarClient;

    static GlobalMenuService()
    {
        // 注册本程序集中的 Mapster IRegister（如 SystemMenuMapper），使 Adapt<MenuResponse>() 填充 Meta（标题/图标/缓存标志）。
        // 缺失该扫描会导致登录菜单树 Meta 为 null，前端侧边栏无标题、isKeepAlive 取值崩溃。CLR 静态构造保证只执行一次。
        TypeAdapterConfig.GlobalSettings.Scan(typeof(SystemMenuMapper).Assembly);
    }

    public GlobalMenuService(CurrentUserContext currentUserContext,
        SqlSugarRepository<GlobalMenuEntity> systemMenuRepository,
        SystemCacheService systemCacheService,
        IServiceProvider serviceProvider,
        ISqlSugarClient sqlSugarClient)
    {
        _currentUserContext = currentUserContext;
        _systemMenuRepository = systemMenuRepository;
        _systemCacheService = systemCacheService;
        _serviceProvider = serviceProvider;
        _sqlSugarClient = sqlSugarClient;
    }

    /// <summary>
    /// 获取登录菜单树；角色编辑器可请求指定用途下本人已持有的动作。
    /// </summary>
    /// <param name="roleUsage">角色用途；省略时只返回导航，不返回按钮。</param>
    /// <returns></returns>
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    [HttpGet("loginMenuTree")]
    [DisplayName("获取登录菜单树")]
    [ApiDescriptionSettings(Name = "GetLoginMenuTree")]
    public async Task<List<MenuResponse>> GetLoginMenuTreeAsync([FromQuery] RoleUsageEnum? roleUsage = null)
    {
        var menuIds = await GetEffectiveMenuIdListAsync();
        if (roleUsage.HasValue)
            { menuIds = await new MenuActionScopeService(_sqlSugarClient).FilterRoleMenuIdsAsync(roleUsage.Value, menuIds); }
        if (menuIds.Count == 0) { return new List<MenuResponse>(); }
        var menuTree = await _systemMenuRepository.AsQueryable()
            .Where(menu => menu.IsEnabled == true && menu.IsDeleted == false && menuIds.Contains(menu.Id))
            .WhereIF(!roleUsage.HasValue, menu => menu.Type != MenuTypeEnum.Button)
            .OrderBy(menu => new { menu.Type, menu.OrderNo, menu.Id })
            .ToTreeAsync(menu => menu.Children, menu => menu.Pid, 0);
        return menuTree.Adapt<List<MenuResponse>>();
    }


    /// <summary>
    /// 获取菜单列表
    /// </summary>
    /// <returns></returns>
    [PlatformScoped]
    [DisplayName("获取菜单列表")]
    [ApiDescriptionSettings(Name = "GetList")]
    public async Task<List<GlobalMenuResponse>> GetListAsync([FromQuery] MenuRequest input)
    {
        var menuIdList = _currentUserContext.SuperAdmin ? new List<long>() : await GetMenuIdListAsync();

        // 有筛选条件时返回list列表（防止构造不出树）
        if (!string.IsNullOrWhiteSpace(input.Title) || input.Type is > 0)
        {
            return (await _systemMenuRepository.AsQueryable()
                                        .Where(u => u.IsDeleted == false)
                                        .WhereIF(!string.IsNullOrWhiteSpace(input.Title), u => u.Title.Contains(input.Title))
                                        .WhereIF(input.Type is > 0, u => u.Type == input.Type)
                                        .WhereIF(menuIdList.Count > 1, u => menuIdList.Contains(u.Id))
                                        .OrderBy(u => u.OrderNo).ToListAsync()).Adapt<List<GlobalMenuResponse>>();
        }

        var menuTree = _currentUserContext.SuperAdmin
                           ? await _systemMenuRepository.AsQueryable()
                                                 .Where(u => u.IsDeleted == false)
                                                 .OrderBy(u => u.OrderNo).ToTreeAsync(u => u.Children, u => u.Pid, 0)
                           : // 超级管理员
                           await _systemMenuRepository.AsQueryable()
                                               .Where(u => u.IsDeleted == false)
                                               .OrderBy(u => u.OrderNo).ToTreeAsync(u => u.Children, u => u.Pid, 0, menuIdList.Select(d => (object)d).ToArray()); // 角色菜单授权时
        return menuTree.Adapt<List<GlobalMenuResponse>>();
    }

    /// <summary>
    /// 增加菜单
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [PlatformScoped]
    [ApiDescriptionSettings(Name = "Add")]
    [HttpPost]
    [DisplayName("增加菜单")]
    public async Task AddMenuAsync(AddMenuRequest input)
    {
        var isExist = input.Type != MenuTypeEnum.Button
                          ? await _systemMenuRepository.IsAnyAsync(u => u.Title == input.Title)
                          : await _systemMenuRepository.IsAnyAsync(u => u.Key == input.Key);
        if (isExist)
        {
            throw BusinessError.Oh(RoleMenuErrorCode.MenuAlreadyExists);
        }

        if (!string.IsNullOrWhiteSpace(input.Name))
        {
            if (await _systemMenuRepository.IsAnyAsync(u => u.Name == input.Name))
            {
                throw BusinessError.Oh(RoleMenuErrorCode.RouteNameDuplicate);
            }
        }

        // 校验菜单参数
        var systemMenu = input.Adapt<GlobalMenuEntity>();
        CheckMenuParam(systemMenu);

        // AddRequest 的 long? RowVersion 为 null 时 Adapt 会把实体默认 0 覆盖为 null，
        // 插入后 row_version 为 NULL，首次乐观锁更新必然冲突（同 InnerAddAsync 兜底）
        systemMenu.RowVersion ??= 0;

        // 管理端新增允许 Key 为空，但启动校验 ValidateDbMenus 要求有效菜单必须带 Key，
        // 缺失会让服务重启直接失败。按 seed 惯例兜底生成：目录/菜单 route:{Name}，按钮 manual:{Permission|Title}
        if (string.IsNullOrWhiteSpace(systemMenu.Key))
        {
            systemMenu.Key = systemMenu.Type == MenuTypeEnum.Button
                ? $"manual:{(string.IsNullOrWhiteSpace(systemMenu.Permission) ? systemMenu.Title : systemMenu.Permission)}"
                : $"route:{systemMenu.Name}";
        }

        await _systemMenuRepository.InsertAsync(systemMenu);

        // 清除缓存
        DeleteMenuCache();
    }

    /// <summary>
    /// 更新菜单
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [PlatformScoped]
    [ApiDescriptionSettings(Name = "Update")]
    [HttpPost]
    [DisplayName("更新菜单")]
    public async Task UpdateMenuAsync(UpdateMenuRequest input)
    {
        if (input.Id == input.Pid)
        {
            throw BusinessError.Oh(RoleMenuErrorCode.NodeEqualsParentForbidden);
        }

        var isExist = input.Type != MenuTypeEnum.Button
                          ? await _systemMenuRepository.IsAnyAsync(u => u.Title == input.Title && u.Type == input.Type && u.Id != input.Id)
                          : await _systemMenuRepository.IsAnyAsync(u => u.Key == input.Key && u.Type == input.Type && u.Id != input.Id);
        if (isExist)
        {
            throw BusinessError.Oh(RoleMenuErrorCode.MenuAlreadyExists);
        }

        // 校验菜单参数
        var systemMenu = input.Adapt<GlobalMenuEntity>();
        CheckMenuParam(systemMenu);

        await _systemMenuRepository.AsUpdateable(systemMenu).ExecuteCommandWithOptLockAsync(true);

        // 清除缓存
        DeleteMenuCache();
    }

    /// <summary>
    /// 删除菜单
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [PlatformScoped]
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除菜单")]
    public async Task DeleteMenuAsync(DeleteMenuRequest input)
    {
        var menuTreeList = await _systemMenuRepository.AsQueryable().ToChildListAsync(u => u.Pid, input.Id, true);
        var menuIdList = menuTreeList.Select(u => u.Id).ToList();

        await _systemMenuRepository.DeleteAsync(u => menuIdList.Contains(u.Id));

        // 角色授权与菜单同在主库，删除菜单时同步清理。
        await CascadeDeleteRoleMenusAsync(menuIdList);

        // 清除缓存
        DeleteMenuCache();
    }

    /// <summary>
    /// 从主库删除指定菜单的角色授权（role_menu）。
    /// </summary>
    private async Task CascadeDeleteRoleMenusAsync(List<long> menuIdList)
    {
        var mainDb = _sqlSugarClient.GetMainDatabaseScope();
        await mainDb.Deleteable<RoleMenuEntity>().Where(u => menuIdList.Contains(u.MenuId)).ExecuteCommandAsync();
    }

    /// <summary>
    /// 增加和编辑时检查菜单数据
    /// </summary>
    /// <param name="menu"></param>
    private static void CheckMenuParam(GlobalMenuEntity menu)
    {
        var permission = menu.Permission;
        if (menu.Type == MenuTypeEnum.Button)
        {
            menu.Name = null;
            menu.Path = null;
            menu.Component = null;
            menu.Icon = null;
            menu.Redirect = null;
            menu.OutLink = null;
            menu.IsHide = false;
            menu.IsKeepAlive = true;
            menu.IsAffix = false;
            menu.IsIframe = false;

            if (string.IsNullOrEmpty(permission))
            {
                throw BusinessError.Oh(RoleMenuErrorCode.PermissionCodeEmpty);
            }
        }
        else
        {
            menu.Permission = null;
        }
    }

    /// <summary>
    /// 获取当前应用与平台的实时按钮集合，不跨应用复用账号缓存。
    /// </summary>
    /// <returns></returns>
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    [DisplayName("获取按钮权限集合")]
    [ApiDescriptionSettings(Name = "GetOwnButtonPermList")]
    public async Task<List<string>> GetOwnButtonPermListAsync()
    {
        var menuIds = await GetEffectiveMenuIdListAsync();
        return await _systemMenuRepository.AsQueryable()
            .Where(menu => menu.Type == MenuTypeEnum.Button && menu.IsEnabled == true && menu.IsDeleted == false)
            .Where(menu => menuIds.Contains(menu.Id))
            .Select(menu => menu.Key ?? string.Empty).ToListAsync();
    }

    /// <summary>
    /// 获取本人当前应用及平台的实时合法菜单Id集合；成员撤权在下一次请求生效。
    /// </summary>
    /// <returns>含目录、页面与显式动作的菜单Id。</returns>
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    [DisplayName("获取已授权菜单Id集合")]
    [ApiDescriptionSettings(Name = "GetOwnMenuIdList")]
    public async Task<List<long>> GetOwnMenuIdListAsync()
    {
        return await GetEffectiveMenuIdListAsync();
    }



    /// <summary>
    /// 获取端点权限目录：(HttpMethod, RoutePath) → <see cref="EndpointPermissionEntry"/>。
    /// <para>由 <c>ApiEndpointCatalogSync</c> 启动时构建并预热；此处请求期按需返回缓存，缓存缺失则即时重建。</para>
    /// </summary>
    [PlatformScoped]
    [DisplayName("获取端点权限目录")]
    public async Task<Dictionary<string, EndpointPermissionEntry>> GetEndpointPermissionMapAsync()
    {
        var map = _systemCacheService.Get<Dictionary<string, EndpointPermissionEntry>>(CacheConst.KeyEndpointByRoute);
        if (map != null && map.Count > 0)
        {
            return map;
        }

        map = await BuildEndpointPermissionMapAsync();
        _systemCacheService.Set(CacheConst.KeyEndpointByRoute, map);
        return map;
    }

    /// <summary>
    /// 失效端点权限目录缓存（绑定/端点变更后调用）。
    /// <para>进程内缓存失效入口，非 HTTP 端点。</para>
    /// </summary>
    [NonAction]
    public void InvalidateEndpointPermissionMap()
    {
        _systemCacheService.Remove(CacheConst.KeyEndpointByRoute);
    }

    private async Task<Dictionary<string, EndpointPermissionEntry>> BuildEndpointPermissionMapAsync()
    {
        var endpointRepository = _serviceProvider.GetRequiredService<SqlSugarRepository<GlobalApiEndpointEntity>>();
        var bindingRepository = _serviceProvider.GetRequiredService<SqlSugarRepository<GlobalMenuEndpointEntity>>();
        var endpoints = await endpointRepository.AsQueryable().Where(u => u.IsEnabled == true).ToListAsync();
        var bindings = await bindingRepository.AsQueryable().Where(binding => binding.IsDeleted == false).ToListAsync();
        var byEndpoint = bindings.GroupBy(b => b.EndpointId).ToDictionary(g => g.Key, g => g.Select(b => b.MenuId).ToHashSet());

        var map = new Dictionary<string, EndpointPermissionEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var ep in endpoints)
        {
            byEndpoint.TryGetValue(ep.Id, out var bound);
            map[ApiEndpointIdentity.ToEndpointKey(ep.HttpMethod, ep.RoutePath)] = new EndpointPermissionEntry
            {
                EndpointId = ep.Id,
                HttpMethod = ApiEndpointIdentity.NormalizeHttpMethod(ep.HttpMethod),
                RoutePath = ep.RoutePath,
                IsPublic = ep.IsPublic,
                IsAuthenticatedOnly = ep.IsAuthenticatedOnly,
                IsPlatformScoped = ep.IsPlatformScoped,
                BoundMenuIds = bound ?? new HashSet<long>(),
            };
        }

        return map;
    }

    /// <summary>
    /// 清除菜单和按钮缓存
    /// </summary>
    private void DeleteMenuCache()
    {
        _systemCacheService.RemoveByPrefixKey(CacheConst.KeyUserMenu);
        _systemCacheService.RemoveByPrefixKey(CacheConst.KeyUserButton);
    }

    /// <summary>按正式端点绑定和当前有效角色计算权限，平台身份不传导至应用。</summary>
    private async Task<List<long>> GetEffectiveMenuIdListAsync()
    {
        if (_currentUserContext.UserId <= 0) { return new List<long>(); }
        var menus = await _systemMenuRepository.AsQueryable()
            .Where(menu => menu.IsEnabled == true && menu.IsDeleted == false).ToListAsync();
        var byId = menus.ToDictionary(menu => menu.Id);
        var endpoints = await new SqlSugarRepository<GlobalApiEndpointEntity>(_sqlSugarClient).AsQueryable()
            .Where(endpoint => endpoint.IsEnabled == true && endpoint.IsDeleted == false
                && endpoint.IsPublic == false && endpoint.IsAuthenticatedOnly == false).ToListAsync();
        var endpointById = endpoints.ToDictionary(endpoint => endpoint.Id);
        var bindings = await new SqlSugarRepository<GlobalMenuEndpointEntity>(_sqlSugarClient).AsQueryable().Where(binding => binding.IsDeleted == false).ToListAsync();
        var platformButtons = new HashSet<long>();
        var applicationButtons = new HashSet<long>();
        foreach (var group in bindings.Where(binding => endpointById.ContainsKey(binding.EndpointId)).GroupBy(binding => binding.MenuId))
        {
            // 混合绑定不推断成任何一侧的合法动作，避免平台按钮意外携带应用权。
            var platform = endpointById[group.First().EndpointId].IsPlatformScoped;
            if (group.All(binding => endpointById[binding.EndpointId].IsPlatformScoped == platform))
                { (platform ? platformButtons : applicationButtons).Add(group.Key); }
        }

        var platformRoles = await new SqlSugarRepository<UserRoleEntity>(_sqlSugarClient).AsQueryable()
            .InnerJoin<RoleEntity>((binding, role) => binding.RoleId == role.Id)
            .Where((binding, role) => binding.UserId == _currentUserContext.UserId && role.Usage == RoleUsageEnum.Platform
                && (role.IsEnabled == null || role.IsEnabled == true) && (role.IsDeleted == null || role.IsDeleted == false))
            .Select((binding, role) => role.Id).ToListAsync();
        var platformGrants = await new SqlSugarRepository<RoleMenuEntity>(_sqlSugarClient).AsQueryable()
            .Where(binding => platformRoles.Contains(binding.RoleId)).Select(binding => binding.MenuId).ToListAsync();
        var platformGrantSet = platformGrants.ToHashSet();
        var effective = platformButtons.Where(id => _currentUserContext.SuperAdmin || platformGrantSet.Contains(id)).ToHashSet();
        if (_currentUserContext.SuperAdmin)
        {
            // 超管专属的平台开发工具与文档外链页（无绑定按钮或自动按钮 Pid=0）仍归平台级可见，不涉及任何应用业务数据。
            foreach (var key in new[] { "route:systemDatabase", "route:systemBackendGuide", "route:systemSqlSugar" })
            {
                effective.Add(StableSeedId.Menu(key));
            }
        }

        var request = _serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext?.Request;
        var applicationId = request == null ? null : GameFrameX.Core.Service.Application.ApplicationAuthorizationService.ReadRequestedApplicationId(request);
        var authorization = new GameFrameX.Core.Service.Application.ApplicationAuthorizationService(_sqlSugarClient);
        var accessible = applicationId.HasValue && await _sqlSugarClient.Queryable<ApplicationEntity>()
            .AnyAsync(application => application.Id == applicationId.Value && application.IsEnabled == true && application.IsDeleted == false);
        if (accessible)
        {
            var roles = await authorization.GetMemberRolesAsync(_currentUserContext.UserId, applicationId!.Value);
            // 复制回调地址仅操作已读取的列表数据；这个显式界面动作没有 HTTP 端点。
            var copyCallback = StableSeedId.Menu("gamePaymentConfigEntity:copyNotifyUrl");
            if (roles.Any(role => role.IsApplicationAdministrator))
            {
                effective.UnionWith(applicationButtons);
                if (effective.Contains(StableSeedId.Menu("gamePaymentConfigEntity:page"))) { effective.Add(copyCallback); }
                effective.Add(StableSeedId.Menu("route:applicationMembers"));
                foreach (var action in new[] { "page", "grantableRoles", "grant", "revoke" })
                    { effective.Add(StableSeedId.Menu("applicationMember:" + action)); }
            }
            else
            {
                var roleIds = roles.Select(role => role.RoleId).ToList();
                var grants = await new SqlSugarRepository<RoleMenuEntity>(_sqlSugarClient).AsQueryable()
                    .Where(binding => roleIds.Contains(binding.RoleId)).Select(binding => binding.MenuId).ToListAsync();
                effective.UnionWith(grants.Where(applicationButtons.Contains));
                if (grants.Contains(copyCallback) && effective.Contains(StableSeedId.Menu("gamePaymentConfigEntity:page")))
                    { effective.Add(copyCallback); }
            }
        }

        // 处罚生效状态是同一处罚分页的第二种视图，沿用该应用的处罚读取授权。
        if (effective.Contains(StableSeedId.Menu("gamePenaltyEntity:page")))
            { effective.Add(StableSeedId.Menu("route:penaltyEnforcement")); }
        if (effective.Contains(StableSeedId.Menu("onlinePlayerTimeline:execute")))
            { effective.Add(StableSeedId.Menu("route:controlledOperation")); }
        effective.Add(StableSeedId.Menu("route:systemUserCenter"));
        effective.Add(StableSeedId.Menu("route:applicationManagement"));
        // 只沿已授权动作向上补导航；绝不由页面向下继承其他按钮或端点。
        foreach (var id in effective.ToArray())
        {
            var current = id;
            while (byId.TryGetValue(current, out var menu) && menu.Pid != 0 && effective.Add(menu.Pid))
            {
                current = menu.Pid;
            }
        }
        // 审计查看、导出、清空独立：只有实际查看权才显示入口。
        foreach (var scope in new[] { "applicationAudit", "globalAudit" })
        {
            var prefixes = scope == "applicationAudit"
                ? new[] { "systemLogOp", "systemLogEx", "systemLogVis", "systemLogDiff" }
                : new[] { "globalLogOperation", "globalLogException", "globalLogVisit", "globalLogDiff" };
            if (!prefixes.Any(prefix => effective.Contains(StableSeedId.Menu(prefix + ":page"))))
                { effective.Remove(StableSeedId.Menu("route:" + scope)); }
        }
        if (!effective.Contains(StableSeedId.Menu("route:applicationAudit")) && !effective.Contains(StableSeedId.Menu("route:globalAudit")))
            { effective.Remove(StableSeedId.Menu("route:audit")); }
        // 六个数据库写动作不接受超管隐式全选、应用角色或其他端点的授权。
        var restricted = menus.Where(menu => DatabaseMutationPermission.IsRestricted(menu.Id, menu.Key)).ToList();
        var explicitGrants = new HashSet<long>();
        if (_currentUserContext.SuperAdmin && restricted.Count != 0 && platformRoles.Count != 0)
        {
            var restrictedIds = restricted.Select(menu => menu.Id).ToList();
            explicitGrants = (await new SqlSugarRepository<UserRoleEntity>(_sqlSugarClient).AsQueryable()
                .InnerJoin<RoleMenuEntity>((user, grant) => user.RoleId == grant.RoleId)
                .Where((user, grant) => user.UserId == _currentUserContext.UserId && platformRoles.Contains(user.RoleId)
                    && restrictedIds.Contains(grant.MenuId)
                    && (user.IsDeleted == null || user.IsDeleted == false) && (user.IsEnabled == null || user.IsEnabled == true)
                    && (grant.IsDeleted == null || grant.IsDeleted == false) && (grant.IsEnabled == null || grant.IsEnabled == true))
                .Select((user, grant) => grant.MenuId).ToListAsync()).ToHashSet();
        }
        foreach (var menu in restricted)
        {
            if (!explicitGrants.Contains(menu.Id)
                || !platformButtons.Contains(menu.Id) || menu.Type != MenuTypeEnum.Button
                || menu.Key == null || menu.Id != StableSeedId.Menu(menu.Key)
                || !bindings.Any(binding => binding.MenuId == menu.Id
                    && binding.IsEnabled != false && endpointById.TryGetValue(binding.EndpointId, out var endpoint)
                    && endpoint.HttpMethod == "POST" && DatabaseMutationPermission.ForRoute(endpoint.RoutePath) == menu.Key))
            {
                effective.Remove(menu.Id);
            }
        }

        return effective.Where(id => byId.ContainsKey(id) && (_currentUserContext.SuperAdmin
            || !MenuSeedCatalog.SuperAdminOnlySubtreeMenuIds.Contains(id)
            || (byId[id].Type == MenuTypeEnum.Button && MenuSeedCatalog.AdminReadableSuperAdminOnlyMenuIds.Contains(id)))).ToList();
    }

    /// <summary>
    /// 获取当前用户菜单Id集合
    /// </summary>
    /// <returns></returns>
    private async Task<List<long>> GetMenuIdListAsync()
    {
        var roleIdList = await _serviceProvider.GetRequiredService<UserRoleService>().GetUserRoleIdListAsync(_currentUserContext.UserId);
        return await _serviceProvider.GetRequiredService<RoleMenuService>().GetRoleMenuIdListAsync(roleIdList);
    }
}
