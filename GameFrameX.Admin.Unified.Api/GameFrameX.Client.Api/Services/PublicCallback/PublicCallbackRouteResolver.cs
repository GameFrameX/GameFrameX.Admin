using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>
/// 公开 provider 回调 URL 路由参数解析与校验服务。
/// <para>回调配置始终读取主库；回调 URL 只携带可选分包标识。</para>
/// </summary>
public sealed class PublicCallbackRouteResolver
{
    private readonly ISqlSugarClient _db;
    public PublicCallbackRouteResolver(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 判断当前请求是否命中公开 provider 回调入口。
    /// </summary>
    public bool IsPublicCallback(HttpContext context)
    {
        return GetEndpoint(context) != null;
    }

    /// <summary>
    /// 从 URL 解析并校验公开 provider 回调上下文。
    /// </summary>
    public PublicCallbackRouteResolveResponse Resolve(HttpContext context)
    {
        var endpoint = GetEndpoint(context);
        if (endpoint == null)
        {
            return PublicCallbackRouteResolveResponse.NotPublicCallback();
        }

        if (!TryReadPositiveLong(context, PublicCallbackRouteContext.PackageRouteKey, out var packageId))
            { return PublicCallbackRouteResolveResponse.Fail("非法分包"); }
        var package = _db.Queryable<GameAppPackageEntity>().First(x => x.Id == packageId && x.IsEnabled == true && x.IsDeleted == false);
        if (package == null || package.ApplicationId <= 0)
            { return PublicCallbackRouteResolveResponse.Fail("分包不存在或未启用"); }
        if (string.Equals(endpoint.CallbackKind, "payment", StringComparison.OrdinalIgnoreCase) &&
            (!TryReadPositiveLong(context, PublicCallbackRouteContext.ApplicationRouteKey, out var routeApplicationId) || routeApplicationId != package.ApplicationId ||
             !_db.Queryable<ApplicationEntity>().Any(x => x.Id == routeApplicationId && x.IsDeleted == false)))
            { return PublicCallbackRouteResolveResponse.Fail("应用与分包不匹配"); }

        return PublicCallbackRouteResolveResponse.Success(new PublicCallbackRouteContext(
                                                            endpoint.Provider,
                                                            endpoint.CallbackKind,
                                                            packageId));
    }

    private static bool TryReadPositiveLong(HttpContext context, string name, out long value)
    {
        return long.TryParse(ReadParameter(context, name), out value) && value > 0;
    }

    private static string? ReadParameter(HttpContext context, string name)
    {
        return context.Request.RouteValues.TryGetValue(name, out var routeValue) ? routeValue?.ToString() : null;
    }

    private static PublicCallbackEndpointAttribute? GetEndpoint(HttpContext context)
    {
        return context.GetEndpoint()?.Metadata.GetMetadata<PublicCallbackEndpointAttribute>();
    }
}
