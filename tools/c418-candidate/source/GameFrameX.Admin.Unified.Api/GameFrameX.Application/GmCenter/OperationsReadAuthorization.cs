using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application;

namespace GameFrameX.Application.GmCenter;

/// <summary>聚合与跨模块读取的来源动作判定，不把入口权限传导为来源数据权限。</summary>
internal static class OperationsReadAuthorization
{
    /// <summary>当前入口已授权后，按同一主体和应用实时检查来源读取动作。</summary>
    /// <remarks>Checks the source action on every request; dashboard and audit access do not imply access to source modules.</remarks>
    internal static async Task<bool> CanReadAsync(ISqlSugarClient database, long applicationId, string route, string method = "POST")
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context?.User.Identity?.IsAuthenticated != true || !long.TryParse(context.User.FindFirst(GameFrameX.Core.Const.ClaimConst.UserId)?.Value, out var userId))
            return false;
        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        // 运营读取沿用既有口径：端点行不检查软删标记，绑定的软删状态交给当前连接的全局过滤器。
        var endpoint = await EndpointBindingReader.FindEndpointAsync(database, method, path, EndpointRowPolicy.IgnoreSoftDeleted);
        if (endpoint == null || endpoint.IsPublic || endpoint.IsPlatformScoped) return false;
        var bindings = await EndpointBindingReader.ReadBoundMenuIdsAsync(database, endpoint.Id, BindingRowPolicy.DeferToQueryFilter);
        return await new ApplicationAuthorizationService(database).AuthorizeEndpointAsync(userId, false,
            new EndpointPermissionEntry { EndpointId = endpoint.Id, RoutePath = path, HttpMethod = method, BoundMenuIds = bindings.ToHashSet() }, applicationId)
            == ApplicationEndpointDecision.Allowed;
    }
}
