using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Authorization;

/// <summary>
/// 实际路由核验：把已声明动作与当前请求的真实方法和路由比对。路由来源只有实际描述符，缺失或不一致一律不通过。
/// </summary>
public static class EndpointRouteVerification
{
    /// <summary>
    /// 当前请求是否命中指定的 HTTP 方法与规范路由；无 HTTP 上下文、无端点描述符或任一不一致均返回 false。
    /// </summary>
    public static bool MatchesDeclaredRoute(HttpContext? context, string httpMethod, string routePath)
        => MatchesCatalogRoute(context, httpMethod, ApiEndpointIdentity.NormalizeRoutePath(routePath));

    /// <summary>目录行的路由保留原始拼写，仅规范化实际 MVC 侧；非规范的存量目录项不能借用当前动作的读约束。</summary>
    public static bool MatchesCatalogRoute(HttpContext? context, string httpMethod, string routePath)
    {
        var actualRoute = (context?.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        return actualRoute != null
               && string.Equals(context!.Request.Method, httpMethod, StringComparison.OrdinalIgnoreCase)
               && string.Equals(ApiEndpointIdentity.NormalizeRoutePath(actualRoute), routePath, StringComparison.OrdinalIgnoreCase);
    }
}
