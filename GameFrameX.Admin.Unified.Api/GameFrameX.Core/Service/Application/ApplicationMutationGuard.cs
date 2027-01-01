using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Global;

namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 运营写入的请求与延迟执行授权边界。目标由请求声明，权限每次从数据库重新判定。
/// </summary>
public static class ApplicationMutationGuard
{
    /// <summary>请求已授权的应用标识键。</summary>
    public const string AuthorizedApplicationKey = "AuthorizedApplicationId";

    /// <summary>请求已授权的平台动作键。</summary>
    public const string PlatformActionKey = "AuthorizedPlatformAction";

    /// <summary>请求授权来源模块键。</summary>
    public const string SourceModuleKey = "AuthorizedSourceModule";

    /// <summary>
    /// 校验真实端点的成员及动作权限，返回可写入的应用标识。后台执行须显式提供持久化应用和发起账号，撤权后拒绝执行。
    /// </summary>
    /// <param name="database">与当前写入或后台任务相同的主库客户端。</param>
    /// <param name="route">原始动作或需额外验证的来源动作的真实目录路由。</param>
    /// <param name="applicationId">后台持久化应用；普通 HTTP 调用仍须与当前请求目标一致。</param>
    /// <param name="userId">后台持久化发起账号；普通 HTTP 调用始终采用已认证的当前账号。</param>
    /// <returns>成员、动作与账号状态均通过验证的目标应用。</returns>
    public static async Task<long> RequireAsync(ISqlSugarClient database, string route, long? applicationId = null, long? userId = null)
    {
        var execution = ApplicationExecutionContext.Current;
        var background = execution != null && execution.ApplicationId == applicationId && execution.UserId == userId;
        var httpContext = background ? null : new HttpContextAccessor().HttpContext;
        if (httpContext != null)
        {
            if (httpContext.User.Identity?.IsAuthenticated != true)
            {
                throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
            }

            var requested = ApplicationAuthorizationService.ReadRequestedApplicationId(httpContext.Request);
            if (applicationId.HasValue)
            {
                RequireSameApplication(applicationId.Value, requested);
            }

            applicationId = requested;
            long.TryParse(httpContext.User.FindFirst(ClaimConst.UserId)?.Value, out var currentUserId);
            userId = currentUserId;
        }

        if (applicationId is not > 0 || userId is not > 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        // 延迟执行与 HTTP 共用主体状态判定，删除或停用账号后不会继续派发。
        if (httpContext == null && !await AuthenticatedSubjectValidator.IsActiveAsync(database, userId.Value))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        var endpoint = await database.Queryable<GlobalApiEndpointEntity>().ClearFilter()
            .Where(item => item.HttpMethod == "POST" && item.RoutePath == path && item.IsEnabled == true && item.IsOrphan == false)
            .FirstAsync();
        if (endpoint == null || endpoint.IsPublic || endpoint.IsPlatformScoped)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        var bindings = await database.Queryable<GlobalMenuEndpointEntity>()
            .Where(item => item.EndpointId == endpoint.Id && item.IsDeleted == false).Select(item => item.MenuId).ToListAsync();
        var entry = new EndpointPermissionEntry
        {
            EndpointId = endpoint.Id, HttpMethod = "POST", RoutePath = path, BoundMenuIds = bindings.ToHashSet()
        };
        var decision = await new ApplicationAuthorizationService(database).AuthorizeEndpointAsync(userId.Value, false, entry, applicationId);
        if (decision == ApplicationEndpointDecision.ApplicationNotFound)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        if (decision != ApplicationEndpointDecision.Allowed)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        if (httpContext != null)
        {
            httpContext.Items[AuthorizedApplicationKey] = applicationId.Value;
            httpContext.Items.TryAdd(SourceModuleKey, path.Split('/')[1]);
            httpContext.Items.Remove("AuthorizedPlatformAction");
        }

        return applicationId.Value;
    }

    /// <summary>关联或持久化对象必须与已授权目标同属一个应用；未知归属和跨应用均按不存在处理。</summary>
    /// <param name="applicationId">已通过授权的目标应用。</param>
    /// <param name="actualApplicationId">持久化对象或关联记录的实际归属；空值视为未知。</param>
    public static void RequireSameApplication(long applicationId, long? actualApplicationId)
    {
        if (applicationId <= 0 || actualApplicationId != applicationId)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }
}