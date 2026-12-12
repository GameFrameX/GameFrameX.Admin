using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Service.Application;

/// <summary>混合资源读取按显式范围授权；来源业务动作逐次查库，不能从审计、文件或诊断权限推导。</summary>
public static class MixedScopeReadGuard
{

    /// <summary>平台入口只认平台目录与平台角色，绝不把缺少应用号解释为平台数据。</summary>
    public static async Task RequirePlatformAsync(ISqlSugarClient database, string route, string method = "POST")
    {
        var userId = await RequireSubjectAsync(database);
        var entry = await EntryAsync(database, route, method, true);
        var context = new HttpContextAccessor().HttpContext!;
        var actualRoute = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (actualRoute == null || !context.Request.Method.Equals(method, StringComparison.OrdinalIgnoreCase)
            || !ApiEndpointIdentity.NormalizeRoutePath(actualRoute).Equals(entry.RoutePath, StringComparison.OrdinalIgnoreCase))
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        if (!new CurrentUserContext(new HttpContextAccessor()).SuperAdmin)
        {
            var menus = await database.Queryable<UserRoleEntity>()
                .InnerJoin<RoleEntity>((binding, role) => binding.RoleId == role.Id)
                .InnerJoin<RoleMenuEntity>((binding, role, menu) => role.Id == menu.RoleId)
                .Where((binding, role, menu) => binding.UserId == userId && role.Usage == RoleUsageEnum.Platform
                    && role.IsEnabled == true && role.IsDeleted == false)
                .Select((binding, role, menu) => menu.MenuId).ToListAsync();
            if (!entry.BoundMenuIds.Overlaps(menus)) throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }
        context.Items["AuthorizedPlatformAction"] = true;
        context.Items.Remove("AuthorizedApplicationId");
        context.Items.Remove("AuthorizedSourceModule");
    }

    /// <summary>仅返回当前应用具有来源模块读取权的显式模块，供 SQL 在计数和投影之前限定。</summary>
    public static async Task<string[]> ReadableSourcesAsync(ISqlSugarClient database, long applicationId, IEnumerable<string> candidates)
    {
        var userId = await RequireSubjectAsync(database);
        var authorization = new ApplicationAuthorizationService(database);
        var result = new List<string>();
        foreach (var source in candidates.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(source) || source.Any(character => !char.IsAsciiLetterOrDigit(character))) continue;
            // 成员目录属于服务内应用管理员门禁，不能把其仅登录声明当作普通来源读权。
            if (source == "applicationMember")
            {
                if ((await authorization.GetMemberRolesAsync(userId, applicationId)).Any(role => role.IsApplicationAdministrator)) result.Add(source);
                continue;
            }
            var path = ApiEndpointIdentity.NormalizeRoutePath($"api/{source}/page");
            var endpoints = await database.Queryable<GlobalApiEndpointEntity>()
                .Where(endpoint => endpoint.RoutePath == path && endpoint.IsEnabled == true && endpoint.IsDeleted == false
                    && endpoint.IsOrphan == false && endpoint.IsPlatformScoped == false && endpoint.IsPublic == false && endpoint.IsAuthenticatedOnly == false)
                .ToListAsync();
            foreach (var endpoint in endpoints)
            {
                var entry = await EntryAsync(database, path, endpoint.HttpMethod, false);
                if (await authorization.AuthorizeEndpointAsync(userId, false, entry, applicationId) == ApplicationEndpointDecision.Allowed)
                {
                    result.Add(source);
                    break;
                }
            }
        }
        return result.ToArray();
    }

    /// <summary>已生成文件在下载时再次验证来源读取权及导出权，撤权后不复用上传时的决定。</summary>
    public static async Task RequireSourceAsync(ISqlSugarClient database, long applicationId, string? source, bool export)
    {
        if (source == null || !(await ReadableSourcesAsync(database, applicationId, new[] { source })).Contains(source))
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (!export || source == "file") return;
        var userId = await RequireSubjectAsync(database);
        var entry = await EntryAsync(database, $"api/{source}/export", "POST", false);
        if (await new ApplicationAuthorizationService(database).AuthorizeEndpointAsync(userId, false, entry, applicationId) != ApplicationEndpointDecision.Allowed)
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    private static async Task<long> RequireSubjectAsync(ISqlSugarClient database)
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context?.User.Identity?.IsAuthenticated != true
            || !long.TryParse(context.User.FindFirst(ClaimConst.UserId)?.Value, out var userId)
            || !await AuthenticatedSubjectValidator.IsActiveAsync(database, userId))
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        return userId;
    }

    private static async Task<EndpointPermissionEntry> EntryAsync(ISqlSugarClient database, string route, string method, bool platform)
    {
        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        var endpoint = await database.Queryable<GlobalApiEndpointEntity>()
            .Where(item => item.HttpMethod == method && item.RoutePath == path && item.IsEnabled == true
                && item.IsDeleted == false && item.IsOrphan == false && item.IsPlatformScoped == platform
                && item.IsPublic == false && item.IsAuthenticatedOnly == false).FirstAsync();
        if (endpoint == null) throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        var bindings = await database.Queryable<GlobalMenuEndpointEntity>()
            .InnerJoin<GlobalMenuEntity>((binding, menu) => binding.MenuId == menu.Id)
            .Where((binding, menu) => binding.EndpointId == endpoint.Id && binding.IsDeleted == false
                && menu.IsDeleted == false && menu.IsEnabled == true)
            .Select((binding, menu) => binding.MenuId).ToListAsync();
        return new EndpointPermissionEntry { EndpointId = endpoint.Id, HttpMethod = method, RoutePath = path,
            IsPlatformScoped = platform, BoundMenuIds = bindings.ToHashSet() };
    }
}
