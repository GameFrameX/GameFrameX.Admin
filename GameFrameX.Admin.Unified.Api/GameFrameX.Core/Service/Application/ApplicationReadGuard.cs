using GameFrameX.Core.Authorization;

namespace GameFrameX.Core.Service.Application;

/// <summary>纯读取入口的实时授权；应用头只声明目标，真实路由和成员动作共同决定可见范围。</summary>
public static class ApplicationReadGuard
{
    /// <summary>在查询、聚合或缓存命中前验证实际 HTTP 动词、路由和当前成员动作；不同只读动作不能互相代授权。</summary>
    public static async Task<long> RequireAsync(ISqlSugarClient database, string route, string httpMethod = "POST")
    {
        var context = new HttpContextAccessor().HttpContext;
        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        var method = ApiEndpointIdentity.NormalizeHttpMethod(httpMethod);
        if (context?.User.Identity?.IsAuthenticated != true || !EndpointRouteVerification.Matches(context, method, path))
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        if (!long.TryParse(context.User.FindFirst(ClaimConst.UserId)?.Value, out var userId)
            || !await AuthenticatedSubjectValidator.IsActiveAsync(database, userId))
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);

        var applicationId = ApplicationAuthorizationService.ReadRequestedApplicationId(context.Request);
        // 读取复核沿用既有口径：只接受未软删的端点行；绑定的软删状态交给当前连接的全局过滤器。
        var endpoint = await EndpointBindingReader.FindEndpointAsync(database, method, path, EndpointRowPolicy.RequireNotSoftDeleted);
        if (endpoint == null || endpoint.IsPublic || endpoint.IsPlatformScoped)
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        var bindings = await EndpointBindingReader.ReadBoundMenuIdsAsync(database, endpoint.Id, BindingRowPolicy.DeferToQueryFilter);
        var decision = await new ApplicationAuthorizationService(database).AuthorizeEndpointAsync(userId, false,
            new EndpointPermissionEntry { EndpointId = endpoint.Id, HttpMethod = method, RoutePath = path, BoundMenuIds = bindings }, applicationId);
        if (decision == ApplicationEndpointDecision.ApplicationNotFound)
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (decision != ApplicationEndpointDecision.Allowed)
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        AuthorizedScopeContext.MarkApplication(context, applicationId!.Value, path.Split('/')[1]);
        return applicationId.Value;
    }
}
