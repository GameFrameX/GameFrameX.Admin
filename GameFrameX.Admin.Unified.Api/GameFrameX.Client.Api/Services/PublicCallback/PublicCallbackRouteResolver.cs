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

        long? packageId = null;
        if (HasParameter(context, "packageId"))
        {
            if (!TryReadPositiveLong(context, "packageId", out var parsedPackageId))
            {
                return PublicCallbackRouteResolveResponse.Fail("非法的 packageId");
            }

            packageId = parsedPackageId;
        }

        // 旧支付路径只在主库确实只有一个应用及一个启用分包时兼容，随后仍须通过 Provider 验签。
        // 多应用或多分包不能从任意首行推断归属；广告回调始终要求显式分包。
        if (!packageId.HasValue && string.Equals(endpoint.CallbackKind, "payment", StringComparison.OrdinalIgnoreCase))
        {
            var applications = _db.Queryable<ApplicationEntity>().ClearFilter().Take(2).ToList();
            if (applications.Count == 1 && applications[0].IsDeleted == false)
            {
                var applicationId = applications[0].Id;
                var packages = _db.Queryable<GameAppPackageEntity>().Where(x => x.ApplicationId == applicationId && x.IsEnabled == true && x.IsDeleted == false).Select(x => x.Id).Take(2).ToList();
                if (packages.Count == 1) packageId = packages[0];
            }
        }
        // 未能建立唯一可信关联时，在任何配置读取或业务处理前拒绝。
        if (!packageId.HasValue)
        {
            return PublicCallbackRouteResolveResponse.Fail("回调必须包含 packageId");
        }

        if (packageId.HasValue && !PackageMatches(packageId.Value))
        {
            return PublicCallbackRouteResolveResponse.Fail("分包不存在或未启用");
        }

        return PublicCallbackRouteResolveResponse.Success(new PublicCallbackRouteContext(
                                                            endpoint.Provider,
                                                            endpoint.CallbackKind,
                                                            packageId));
    }

    private bool PackageMatches(long packageId)
    {
        return _db.Queryable<GameAppPackageEntity>()
                  .Any(package => package.Id == packageId && package.IsEnabled == true && package.IsDeleted == false && package.ApplicationId > 0);
    }

    private static bool TryReadPositiveLong(HttpContext context, string name, out long value)
    {
        return long.TryParse(ReadParameter(context, name), out value) && value > 0;
    }

    private static bool HasParameter(HttpContext context, string name)
    {
        return context.Request.RouteValues.ContainsKey(name);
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
