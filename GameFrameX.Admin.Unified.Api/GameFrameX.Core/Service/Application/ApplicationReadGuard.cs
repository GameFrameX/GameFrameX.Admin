using GameFrameX.Core.Authorization;
using GameFrameX.Entity.Global;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Service.Application;

/// <summary>纯读取入口的实时授权；应用头只声明目标，真实路由和成员动作共同决定可见范围。</summary>
public static class ApplicationReadGuard
{
    /// <summary>在查询、聚合或缓存命中前验证实际 HTTP 动词、路由和当前成员动作；不同只读动作不能互相代授权。</summary>
    public static async Task<long> RequireAsync(ISqlSugarClient database, string route, string httpMethod = "POST")
    {
        var context = new HttpContextAccessor().HttpContext;
        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        var method = httpMethod.ToUpperInvariant();
        var actualRoute = (context?.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (context?.User.Identity?.IsAuthenticated != true || actualRoute == null
                                                            || !string.Equals(context.Request.Method, method, StringComparison.OrdinalIgnoreCase)
                                                            || !string.Equals(ApiEndpointIdentity.NormalizeRoutePath(actualRoute), path, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        if (!long.TryParse(context.User.FindFirst(ClaimConst.UserId)?.Value, out var userId)
            || !await AuthenticatedSubjectValidator.IsActiveAsync(database, userId))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        var applicationId = ApplicationAuthorizationService.ReadRequestedApplicationId(context.Request);
        var endpoint = await database.Queryable<GlobalApiEndpointEntity>().ClearFilter()
            .Where(row => row.HttpMethod == method && row.RoutePath == path && row.IsEnabled == true && row.IsOrphan == false && row.IsDeleted == false)
            .FirstAsync();
        if (endpoint == null || endpoint.IsPublic || endpoint.IsPlatformScoped)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        var bindings = await database.Queryable<GlobalMenuEndpointEntity>()
            .Where(row => row.EndpointId == endpoint.Id).Select(row => row.MenuId).ToListAsync();
        var decision = await new ApplicationAuthorizationService(database).AuthorizeEndpointAsync(userId, false,
            new EndpointPermissionEntry { EndpointId = endpoint.Id, HttpMethod = method, RoutePath = path, BoundMenuIds = bindings.ToHashSet() }, applicationId);
        if (decision == ApplicationEndpointDecision.ApplicationNotFound)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        if (decision != ApplicationEndpointDecision.Allowed)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        context.Items[ApplicationMutationGuard.AuthorizedApplicationKey] = applicationId!.Value;
        context.Items[ApplicationMutationGuard.SourceModuleKey] = path.Split('/')[1];
        context.Items.Remove(ApplicationMutationGuard.PlatformActionKey);
        return applicationId.Value;
    }
}