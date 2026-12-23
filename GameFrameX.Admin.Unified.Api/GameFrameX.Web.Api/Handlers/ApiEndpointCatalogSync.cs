using System.Reflection;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Const;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using GameFrameX.Foundation.Utility;

namespace GameFrameX.Web.Api.Handlers;

/// <summary>
/// API 端点目录启动同步。
/// <para>Host 启动后：枚举 ASP.NET Core MVC 发现的全部 Admin API 端点 → 与 <see cref="GlobalApiEndpointEntity"/> 对账（匹配/孤儿/新增）
/// → 按 DB <c>global_menu.Permission</c>（routeName）一次性回填 <see cref="GlobalMenuEndpointEntity"/> 绑定
/// → 将辅助接口归入对应业务动作 → 构建并预热请求期端点权限缓存。</para>
/// <para>异常上抛让 Host fail-fast：避免目录空导致 JwtHandler 静默锁死全部已登录请求。</para>
/// </summary>
public sealed class ApiEndpointCatalogSync : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ApiEndpointCatalogSync> _logger;

    public ApiEndpointCatalogSync(IServiceProvider serviceProvider, ILogger<ApiEndpointCatalogSync> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using (var scope = _serviceProvider.CreateScope())
        {
            var provider = scope.ServiceProvider;

            var endpointRepository = provider.GetRequiredService<SqlSugarRepository<GlobalApiEndpointEntity>>();
            var bindingRepository = provider.GetRequiredService<SqlSugarRepository<GlobalMenuEndpointEntity>>();
            var menuRepository = provider.GetRequiredService<SqlSugarRepository<GlobalMenuEntity>>();
            var actionDescriptors = provider.GetRequiredService<IActionDescriptorCollectionProvider>();
            var cache = provider.GetRequiredService<SystemCacheService>();

            // 仅 Admin 主机（Web.Entry）运行：Client.Api/Hub.Api 没有 SystemCacheService 等依赖。
            // 通过是否存在 SystemCacheService 判定（上面 GetRequiredService 已会在缺失时抛异常，这里只做早退日志）。
            Dictionary<string, LiveEndpoint> liveEndpoints = new(StringComparer.OrdinalIgnoreCase);
            var now = TimerHelper.UnixTimeSeconds();

            var tran = await endpointRepository.Context.Ado.UseTranAsync(async () =>
            {
                liveEndpoints = CollectLiveEndpoints(actionDescriptors);
                await ReconcileEndpointsAsync(endpointRepository, liveEndpoints, now);
                await MigrateBindingsFromMenuPermissionAsync(menuRepository, endpointRepository, bindingRepository);
                await BindBusinessEndpointsAsync(endpointRepository, bindingRepository, menuRepository);
            });
            if (!tran.IsSuccess)
            {
                throw new InvalidOperationException("ApiEndpointCatalogSync 事务同步失败。", tran.ErrorException);
            }

            MenuSeedCatalog.LoadFromDb(menuRepository.Context);
            InvalidateAuthorizationCaches(cache);
            await WarmEndpointPermissionCacheAsync(endpointRepository, bindingRepository, cache);

            _logger.LogInformation("ApiEndpointCatalogSync 完成：活端点 {Live}，登录态白名单 {AuthOnly}。", liveEndpoints.Count, liveEndpoints.Values.Count(e => e.IsAuthenticatedOnly));
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private static void InvalidateAuthorizationCaches(SystemCacheService cache)
    {
        cache.Remove(CacheConst.KeyEndpointByRoute);
        cache.RemoveByPrefixKey(CacheConst.KeyUserMenu);
        cache.RemoveByPrefixKey(CacheConst.KeyUserButton);
    }

    /// <summary>
    /// 枚举 MVC 发现的活端点，归一化为 (HttpMethod, RoutePath) → 元数据。
    /// </summary>
    private Dictionary<string, LiveEndpoint> CollectLiveEndpoints(IActionDescriptorCollectionProvider provider)
    {
        var map = new Dictionary<string, LiveEndpoint>(StringComparer.OrdinalIgnoreCase);
        foreach (var ad in provider.ActionDescriptors.Items)
        {
            if (ad is not ControllerActionDescriptor cad)
            {
                continue;
            }

            var template = cad.AttributeRouteInfo?.Template;
            if (string.IsNullOrWhiteSpace(template))
            {
                // 约定路由（HomeController default）不作为权限点。
                continue;
            }

            var routePath = ApiEndpointIdentity.NormalizeRoutePath(template);
            if (string.IsNullOrEmpty(routePath) || !routePath.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (cad.MethodInfo.GetCustomAttribute<NonActionAttribute>() != null)
            {
                continue;
            }

            var isPublic = cad.EndpointMetadata.OfType<AllowAnonymousAttribute>().Any()
                           || cad.MethodInfo.GetCustomAttribute<AllowAnonymousAttribute>() != null;
            // 「仅需登录」档与匿名档同源判定：直接扫 [AuthenticatedOnly] 特性（声明即登记），
            // 不再经由手写路由清单 → 中转表 → HashSet 三跳，routePath 由 ActionDescriptor 现算，登记侧与路由侧不可能漂移。
            var isAuthenticatedOnly = cad.EndpointMetadata.OfType<AuthenticatedOnlyAttribute>().Any()
                                      || cad.MethodInfo.GetCustomAttribute<AuthenticatedOnlyAttribute>() != null;
            // 平台级操作按 [PlatformScoped] 特性登记；未登记的非公开、非仅需登录端点一律按目标应用的成员授权判定。
            var isPlatformScoped = cad.EndpointMetadata.OfType<PlatformScopedAttribute>().Any()
                                   || cad.MethodInfo.GetCustomAttribute<PlatformScopedAttribute>() != null;
            var httpMethods = AdminApiEndpointMetadata.GetHttpMethods(cad.EndpointMetadata);

            var display = routePath.Split('/').Last() switch
            {
                "select" => "下拉选择",
                "selectstring" => "下拉搜索",
                _ => TryGetApiDescriptionSettingsName(cad.MethodInfo) ?? cad.ActionName,
            };

            foreach (var httpMethod in httpMethods)
            {
                var method = ApiEndpointIdentity.NormalizeHttpMethod(httpMethod);
                var endpointKey = ApiEndpointIdentity.ToEndpointKey(method, routePath);
                if (string.IsNullOrEmpty(endpointKey))
                {
                    continue;
                }

                if (map.TryGetValue(endpointKey, out var existing))
                {
                    _logger.LogWarning("端点重复被多个方法占用，保留首个：{EndpointKey}（已有 {Prev}，跳过 {Skip}）",
                                       endpointKey, existing.Controller + "." + existing.Action, cad.ControllerName + "." + cad.ActionName);
                    continue;
                }

                map[endpointKey] = new LiveEndpoint
                {
                    HttpMethod = method,
                    RoutePath = routePath,
                    DisplayName = display,
                    Controller = cad.ControllerName,
                    Action = cad.ActionName,
                    IsPublic = isPublic,
                    IsAuthenticatedOnly = isAuthenticatedOnly,
                    IsPlatformScoped = isPlatformScoped,
                };
            }
        }

        return map;
    }

    /// <summary>
    /// 与 DB 对账：匹配更新描述、孤儿禁用、新增登记。Id 不变 → 绑定与授权零漂移。
    /// </summary>
    private async Task ReconcileEndpointsAsync(SqlSugarRepository<GlobalApiEndpointEntity> repository, Dictionary<string, LiveEndpoint> liveEndpoints, long now)
    {
        // 临时清除查询过滤器（ISafeDeletedFilter/ISafeEnabledFilter），让对账能看到被软删除/禁用的物理行。
        // 否则活端点匹配不到被遮挡的同键行 → 走插入分支 → 撞全表唯一约束 ux_global_api_endpoint_method_route。
        // 与本文件 menuRepository/bindingRepository 的 ClearAndBackup 写法、SqlSugarSetup seed upsert 的 QueryFilter.ClearAsync() 同因。
        repository.Context.QueryFilter.ClearAndBackup();
        try
        {
            var rows = await repository.AsQueryable().ToListAsync();
            var byEndpoint = rows.ToDictionary(r => ApiEndpointIdentity.ToEndpointKey(r.HttpMethod, r.RoutePath), r => r, StringComparer.OrdinalIgnoreCase);

            foreach (var live in liveEndpoints.Values)
            {
                var endpointKey = ApiEndpointIdentity.ToEndpointKey(live.HttpMethod, live.RoutePath);
                if (byEndpoint.TryGetValue(endpointKey, out var row))
                {
                    var dirty = false;
                    if (row.HttpMethod != live.HttpMethod)
                    {
                        row.HttpMethod = live.HttpMethod;
                        dirty = true;
                    }

                    if (row.DisplayName != live.DisplayName)
                    {
                        row.DisplayName = live.DisplayName;
                        dirty = true;
                    }

                    if (row.Controller != live.Controller)
                    {
                        row.Controller = live.Controller;
                        dirty = true;
                    }

                    if (row.Action != live.Action)
                    {
                        row.Action = live.Action;
                        dirty = true;
                    }

                    if (row.IsPublic != live.IsPublic)
                    {
                        row.IsPublic = live.IsPublic;
                        dirty = true;
                    }

                    if (row.IsAuthenticatedOnly != live.IsAuthenticatedOnly)
                    {
                        row.IsAuthenticatedOnly = live.IsAuthenticatedOnly;
                        dirty = true;
                    }

                    if (row.IsPlatformScoped != live.IsPlatformScoped)
                    {
                        row.IsPlatformScoped = live.IsPlatformScoped;
                        dirty = true;
                    }

                    if (row.IsOrphan)
                    {
                        row.IsOrphan = false;
                        dirty = true;
                    }

                    if (row.IsEnabled != true)
                    {
                        row.IsEnabled = true;
                        dirty = true;
                    }

                    // 复活被软删除的行：否则运行期缓存查询（带过滤器）仍看不到该端点，授权漏口。
                    if (row.IsDeleted == true)
                    {
                        row.IsDeleted = false;
                        dirty = true;
                    }

                    row.LastSeenTime = now;
                    if (dirty)
                    {
                        await repository.AsUpdateable(row).ExecuteCommandAsync();
                    }
                }
                else
                {
                    var inserted = new GlobalApiEndpointEntity
                    {
                        HttpMethod = live.HttpMethod,
                        RoutePath = live.RoutePath,
                        DisplayName = live.DisplayName,
                        Controller = live.Controller,
                        Action = live.Action,
                        IsPublic = live.IsPublic,
                        IsAuthenticatedOnly = live.IsAuthenticatedOnly,
                        IsPlatformScoped = live.IsPlatformScoped,
                        IsOrphan = false,
                        IsEnabled = true,
                        FirstSeenTime = now,
                        LastSeenTime = now,
                    };
                    var storageable = repository.Context.Storageable(new List<GlobalApiEndpointEntity> { inserted, });
                    storageable.WhereColumns(new[] { nameof(GlobalApiEndpointEntity.HttpMethod), nameof(GlobalApiEndpointEntity.RoutePath), });
                    var storage = storageable.ToStorage();
                    await storage.AsInsertable.ExecuteCommandAsync();
                    await storage.AsUpdateable.ExecuteCommandAsync();
                    _logger.LogInformation("新增端点权限点：{Route}（{Ctrl}.{Act}）—— 默认不授权任何角色。", live.RoutePath, live.Controller, live.Action);
                }
            }

            // 孤儿：DB 有、活端点无。软删除行已“死”，跳过以免清过滤器后多余 update。
            var orphanCount = 0;
            foreach (var row in rows)
            {
                if (row.IsDeleted == true)
                {
                    continue;
                }

                if (liveEndpoints.ContainsKey(ApiEndpointIdentity.ToEndpointKey(row.HttpMethod, row.RoutePath)))
                {
                    continue;
                }

                if (!row.IsOrphan || row.IsEnabled != false)
                {
                    row.IsOrphan = true;
                    row.IsEnabled = false;
                    row.LastSeenTime = now;
                    await repository.AsUpdateable(row).ExecuteCommandAsync();
                }

                orphanCount++;
            }

            if (orphanCount > 0)
            {
                _logger.LogWarning("端点孤儿 {Count} 个（DB 有行但本次扫描无活端点，已禁用并保留授权）。", orphanCount);
            }
        }
        finally
        {
            repository.Context.QueryFilter.Restore();
        }
    }

    /// <summary>
    /// 一次性迁移：读 DB global_menu 按钮 Permission（routeName）→ RoutePath → 匹配 api_endpoint → 回填 global_menu_endpoint。
    /// 幂等。**不**读 .g.cs 文件，保证 删源生成器后仍可迁移。**不**动 Id/Key/role_menu。
    /// </summary>
    private async Task MigrateBindingsFromMenuPermissionAsync(
        SqlSugarRepository<GlobalMenuEntity> menuRepository,
        SqlSugarRepository<GlobalApiEndpointEntity> endpointRepository,
        SqlSugarRepository<GlobalMenuEndpointEntity> bindingRepository)
    {
        var buttons = await menuRepository.AsQueryable()
                                   .Where(u => u.Type == MenuTypeEnum.Button && u.IsDeleted == false && u.IsEnabled == true && u.Permission != null && u.Permission != "")
                                   .Select(u => new { u.Id, u.Permission, })
                                   .ToListAsync();

        if (buttons.Count == 0)
        {
            return;
        }

        var endpoints = await endpointRepository.AsQueryable().Where(u => u.IsEnabled == true).ToListAsync();
        var endpointsByPath = endpoints.ToLookup(e => e.RoutePath, StringComparer.OrdinalIgnoreCase);

        var existingBindings = await bindingRepository.AsQueryable().ClearFilter()
                                               .Select(u => new { u.Id, u.MenuId, u.EndpointId, u.IsDeleted, u.IsAuto, })
                                               .ToListAsync();
        var existing = existingBindings.ToDictionary(b => new BindingKey(b.MenuId, b.EndpointId));
        var toRestore = new List<long>();

        var toInsert = new List<GlobalMenuEndpointEntity>();
        var orphanButtons = 0;
        var orphanButtonIds = new List<long>();
        foreach (var btn in buttons)
        {
            var routePath = ApiEndpointIdentity.RouteNameToRoutePath(btn.Permission);
            var matchedEndpoints = string.IsNullOrEmpty(routePath)
                                       ? new List<GlobalApiEndpointEntity>()
                                       : endpointsByPath[routePath].ToList();
            if (matchedEndpoints.Count == 0 && !string.IsNullOrEmpty(routePath))
            {
                var parameterizedPrefix = routePath + "/{";
                matchedEndpoints = endpoints
                                   .Where(u => u.RoutePath.StartsWith(parameterizedPrefix, StringComparison.OrdinalIgnoreCase))
                                   .ToList();
            }

            if (matchedEndpoints.Count == 0)
            {
                // Permission 指向已不存在的路由（孤立按钮）：其历史显式绑定已无意义，一并清理，防止旧键继续挂在其他端点上。
                orphanButtonIds.Add(btn.Id);
                orphanButtons++;
                continue;
            }

            foreach (var endpoint in matchedEndpoints)
            {
                var key = new BindingKey(btn.Id, endpoint.Id);
                if (existing.TryGetValue(key, out var previous))
                {
                    if (previous.IsDeleted == true || previous.IsAuto) { toRestore.Add(previous.Id); }
                    continue;
                }

                toInsert.Add(new GlobalMenuEndpointEntity { MenuId = btn.Id, EndpointId = endpoint.Id, IsAuto = false, });
            }
        }

        if (toRestore.Count > 0)
            { await bindingRepository.AsUpdateable().SetColumns(binding => new GlobalMenuEndpointEntity { IsDeleted = false, IsAuto = false })
                .Where(binding => toRestore.Contains(binding.Id)).ExecuteCommandAsync(); }

        if (toInsert.Count > 0)
        {
            await bindingRepository.AsInsertable(toInsert).ExecuteCommandAsync();
        }

        if (orphanButtonIds.Count > 0)
        {
            await bindingRepository.AsDeleteable()
                                  .Where(binding => binding.IsAuto == false && orphanButtonIds.Contains(binding.MenuId))
                                  .ExecuteCommandAsync();
        }

        _logger.LogInformation("绑定迁移：按钮 {Button}，回填 {Filled}，孤立按钮 {Orphan}。", buttons.Count, toInsert.Count, orphanButtons);
    }


    /// <summary>根据已启用的业务按钮推导辅助接口绑定，并撤销上一版的独立自动菜单。</summary>
    private async Task BindBusinessEndpointsAsync(
        SqlSugarRepository<GlobalApiEndpointEntity> endpointRepository,
        SqlSugarRepository<GlobalMenuEndpointEntity> bindingRepository,
        SqlSugarRepository<GlobalMenuEntity> menuRepository)
    {
        var legacyMenuIds = await menuRepository.AsQueryable().ClearFilter()
            .Where(menu => menu.Key != null && menu.Key.StartsWith("permission:auto:"))
            .Select(menu => menu.Id).ToListAsync();
        if (legacyMenuIds.Count > 0)
            { await menuRepository.AsUpdateable().SetColumns(menu => new GlobalMenuEntity { IsDeleted = true })
                .Where(menu => legacyMenuIds.Contains(menu.Id) && menu.IsDeleted == false).ExecuteCommandAsync(); }

        var obsoleteMenuIds = legacyMenuIds.Concat(new[] { "sessionKey:update", "appSignatureKey:update", "gameLoginTicketKey:update",
            "gameAppAssetPackageVersion:restore", "systemUser:detail", "gameAppAssetPackageVersion:history" }
            .Select(StableSeedId.Menu)).ToHashSet();
        var endpoints = await endpointRepository.AsQueryable()
            .Where(ep => ep.IsEnabled == true && ep.IsPublic == false && ep.IsAuthenticatedOnly == false).ToListAsync();
        var buttons = await menuRepository.AsQueryable().ClearFilter().Where(menu => menu.Type == MenuTypeEnum.Button
            && menu.Permission != null && menu.IsDeleted == false).ToListAsync();
        var declaredPaths = buttons.Select(menu => ApiEndpointIdentity.RouteNameToRoutePath(menu.Permission)).ToHashSet();
        var endpointsById = endpoints.ToDictionary(ep => ep.Id);
        var buttonsById = buttons.Where(menu => menu.IsEnabled == true).ToDictionary(menu => menu.Id);
        var bindings = await bindingRepository.AsQueryable().ClearFilter().ToListAsync();
        var explicitBindings = bindings.Where(row => !row.IsAuto && row.IsDeleted != true
            && !obsoleteMenuIds.Contains(row.MenuId) && buttonsById.ContainsKey(row.MenuId) && endpointsById.ContainsKey(row.EndpointId)).ToList();
        var explicitEndpoints = explicitBindings.Select(row => row.EndpointId).ToHashSet();
        var owners = explicitBindings.Where(row => endpointsById[row.EndpointId].RoutePath ==
                ApiEndpointIdentity.RouteNameToRoutePath(buttonsById[row.MenuId].Permission))
            .ToLookup(row => new OwnerKey(endpointsById[row.EndpointId].RoutePath, endpointsById[row.EndpointId].IsPlatformScoped));
        var desired = new HashSet<BindingKey>();
        foreach (var ep in endpoints.Where(ep => !explicitEndpoints.Contains(ep.Id) && !declaredPaths.Contains(ep.RoutePath) && !FixedDenialRoutes.Contains(ep.RoutePath)))
        {
            foreach (var ownerPath in BusinessPermissionRoutes(ep))
            {
                // 管理员可读的超管专属例外只适用于原显式端点，不向辅助端点传导。
                var ids = owners[new OwnerKey(ownerPath, ep.IsPlatformScoped)].Select(row => row.MenuId)
                    .Where(id => !buttonsById[id].AllowAdminWhenSuperAdminOnly).Distinct().ToArray();
                if (!declaredPaths.Contains(ownerPath)) { continue; }
                foreach (var id in ids) { desired.Add(new BindingKey(id, ep.Id)); }
                break;
            }
        }

        var staleIds = bindings.Where(row => row.IsDeleted != true && (obsoleteMenuIds.Contains(row.MenuId)
            || row.IsAuto && !desired.Contains(new BindingKey(row.MenuId, row.EndpointId)))).Select(row => row.Id).ToList();
        if (staleIds.Count > 0)
            { await bindingRepository.AsUpdateable().SetColumns(row => new GlobalMenuEndpointEntity { IsDeleted = true })
                .Where(row => staleIds.Contains(row.Id)).ExecuteCommandAsync(); }

        var existing = bindings.ToDictionary(row => new BindingKey(row.MenuId, row.EndpointId));
        var restore = desired.Where(key => existing.TryGetValue(key, out var row) && row.IsDeleted == true)
            .Select(key => existing[key].Id).ToList();
        if (restore.Count > 0)
            { await bindingRepository.AsUpdateable().SetColumns(row => new GlobalMenuEndpointEntity { IsAuto = true, IsDeleted = false })
                .Where(row => restore.Contains(row.Id)).ExecuteCommandAsync(); }

        var additions = desired.Where(key => !existing.ContainsKey(key)).Select(key => new GlobalMenuEndpointEntity
            { MenuId = key.MenuId, EndpointId = key.EndpointId, IsAuto = true }).ToList();
        if (additions.Count > 0) { await bindingRepository.AsInsertable(additions).ExecuteCommandAsync(); }
    }

    private static IEnumerable<string> BusinessPermissionRoutes(GlobalApiEndpointEntity endpoint)
    {
        var parts = endpoint.RoutePath.Split('/');
        if (parts.Length == 3 && endpoint.HttpMethod == "POST" && parts[2] is "select" or "selectstring")
        {
            // 同业务先复用配对的下拉动作，未单设下拉权限的业务复用查询动作。
            var controller = $"api/{parts[1]}/";
            yield return controller + (parts[2] == "select" ? "selectstring" : "select");
            yield return controller + "page";
        }
        else { if (endpoint.HttpMethod == "GET" && ReadPermissionOwners.TryGetValue(endpoint.RoutePath, out var owner))
        {
            yield return owner;
        } }
    }

    private static readonly Dictionary<string, string> ReadPermissionOwners = new(StringComparer.Ordinal)
    {
        ["api/gameredeemcodeuserecord/gameareaentityareaiddropdown"] = "api/gameredeemcodeuserecord/page",
        ["api/globaldictionarytype/list"] = "api/globaldictionarytype/page",
        ["api/globaldictionarydata/list"] = "api/globaldictionarydata/page",
        ["api/globalmenu/endpointpermissionmapasync"] = "api/globalmenu/list",
        ["api/systemconfig/list"] = "api/systemconfig/page",
        ["api/systemconfig/grouplist"] = "api/systemconfig/page",
        ["api/systemdatabase/columnlist"] = "api/systemdatabase/list",
        ["api/systemdatabase/tablelist/{configid}"] = "api/systemdatabase/list",
        ["api/systemdatabase/dbtypelist/{configid}"] = "api/systemdatabase/list",
    };

    /// <summary>
    /// 构建并预热请求期端点权限缓存：(HttpMethod, RoutePath) → (EndpointId, IsPublic, IsAuthenticatedOnly, 绑定按钮 MenuId 集)。
    /// </summary>
    private async Task WarmEndpointPermissionCacheAsync(
        SqlSugarRepository<GlobalApiEndpointEntity> endpointRepository,
        SqlSugarRepository<GlobalMenuEndpointEntity> bindingRepository,
        SystemCacheService cache)
    {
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

        cache.Set(CacheConst.KeyEndpointByRoute, map);
        cache.RemoveByPrefixKey(CacheConst.KeyUserMenu);
        cache.RemoveByPrefixKey(CacheConst.KeyUserButton);
    }

    // These methods reject the operation even for an application administrator. The HTTP routes
    // remain for compatible denial responses, but have no runtime-generated grant.
    private static readonly HashSet<string> FixedDenialRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "api/gameAdvertisementReward/add", "api/gameAdvertisementReward/update",
        "api/gameOrderFulfillment/add", "api/gameOrderFulfillment/update",
        "api/gameOrder/add", "api/gameWebShopOrder/add", "api/gameUser/update",
        "api/sessionKey/delete", "api/appSignatureKey/delete", "api/gameLoginTicketKey/delete",
    };

    private static string? TryGetApiDescriptionSettingsName(MethodInfo method)
    {
        foreach (var a in method.GetCustomAttributes(true))
        {
            var t = a.GetType();
            if (t.Name != nameof(GameFrameX.Core.Api.ApiDescriptionSettingsAttribute))
            {
                continue;
            }

            var name = t.GetProperty(nameof(GameFrameX.Core.Api.ApiDescriptionSettingsAttribute.Name))?.GetValue(a) as string;
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        return null;
    }

    private sealed class LiveEndpoint
    {
        public string HttpMethod { get; set; } = string.Empty;
        public string RoutePath { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? Controller { get; set; }
        public string? Action { get; set; }
        public bool IsPublic { get; set; }
        public bool IsAuthenticatedOnly { get; set; }
        public bool IsPlatformScoped { get; set; }
    }

    private readonly record struct OwnerKey(string RoutePath, bool IsPlatformScoped);
    private sealed record BindingKey(long MenuId, long EndpointId);
}
