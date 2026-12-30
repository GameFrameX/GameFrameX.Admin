using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Const;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.PlatformJwt;
using GameFrameX.Core.Utility;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace GameFrameX.Web.Api.Handlers;

/// <summary>
/// Admin JWT 与菜单权限授权处理器。
/// </summary>
public class JwtHandler : AuthorizationHandler<AdminJwtRequirement>
{
    private readonly IServiceProvider _serviceProvider;

    public JwtHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// 自动刷新Token
    /// </summary>
    /// <param name="context"></param>
    /// <param name="requirement"></param>
    /// <returns></returns>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminJwtRequirement requirement)
    {
        if (_serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext is not DefaultHttpContext httpContext)
        {
            context.Fail();
            return;
        }

        // 获取Token过期时间
        using (var serviceScope = _serviceProvider.CreateScope())
        {
            var systemConfigService = serviceScope.ServiceProvider.GetRequiredService<SystemConfigService>();
            var platformJwtTokenService = serviceScope.ServiceProvider.GetRequiredService<PlatformJwtTokenService>();
            var tokenExpire = await systemConfigService.GetTokenExpireAsync();
            var refreshTokenExpire = await systemConfigService.GetRefreshTokenExpireAsync();

            if (await platformJwtTokenService.AutoRefreshTokenAsync(context, httpContext, tokenExpire, refreshTokenExpire) && await CheckAuthorizeAsync(httpContext))
            {
                context.Succeed(requirement);
            }
            else
            {
                context.Fail(); // 授权失败
            }
        }
    }

    /// <summary>
    /// 权限校验核心逻辑（接口驱动版）。
    /// <para>全部登录模式走同一条判定链，登录模式声明不改变授权结果：</para>
    /// <para>已认证主体须仍有效（账号存在、未删除、未停用，每次请求直查账号表），否则按未登录拒绝；</para>
    /// <para>SignalR Hub 连接按「仅登录」放行，hub 方法级授权由 Hub 内部治理；</para>
    /// <para>平台级端点判定链：超管放行 → 端点 RoutePath 查权限目录 → 公开/仅需登录放行 →
    /// 空绑定拒绝 → 绑定按钮 MenuId 集 ∩ 用户已授权 MenuId 集 非空放行。</para>
    /// <para>应用级端点（未登记为平台级操作）按目标应用判定：请求头声明目标应用，账号须是该应用成员并在应用内持有对应动作；
    /// 超级管理员同样须有成员授权。无成员授权、应用不存在或缺目标应用时响应与目标不存在一致。</para>
    /// <para>授权令牌是按钮 MenuId（稳定），既非路径也非 routeName。详见 ApiEndpointCatalogSync。</para>
    /// </summary>
    /// <param name="httpContext"></param>
    /// <returns></returns>
    internal static async Task<bool> CheckAuthorizeAsync(DefaultHttpContext httpContext)
    {
        // 关键逻辑：令牌只证明曾经登录。已认证主体每次请求都确认账号仍然有效，删除或停用账号后其既有会话的
        // 下一次请求即被拒绝，仅需登录的端点与 Hub 入口同样适用。匿名协议（未认证请求）不在此列。
        if (httpContext.User.Identity?.IsAuthenticated == true
            && !await AuthenticatedSubjectValidator.IsActiveAsync(httpContext.RequestServices.GetRequiredService<ISqlSugarClient>(), httpContext.User))
        {
            await PlatformJwtAuthenticationSetup.WriteUnauthorizedAsync(httpContext);
            return false;
        }

        var isSuperAdmin = httpContext.User.FindFirst(ClaimConst.AccountType)?.Value == ((int)AccountTypeEnum.SuperAdmin).ToString();

        // SignalR Hub 连接（WebSocket 握手）不属于 MVC 端点目录，下方的端点目录查询会一律 403；
        // 连接建立按「仅登录」放行（主体有效性已在上方校验），hub 方法级授权由 Hub 内部治理。
        if (httpContext.Request.Path.StartsWithSegments("/hubs"))
        {
            return true;
        }

        var endpointKey = ApiEndpointIdentity.FromRequestEndpointKey(httpContext.Request.Method, httpContext.Request.Path.Value, GetEndpointRouteTemplate(httpContext));
        if (string.IsNullOrEmpty(endpointKey))
        {
            return false;
        }

        var systemMenuService = httpContext.RequestServices.GetRequiredService<GlobalMenuService>();
        var map = await systemMenuService.GetEndpointPermissionMapAsync();
        if (map == null || map.Count == 0 || !map.TryGetValue(endpointKey, out var entry))
        {
            // 未知端点（未登记或目录未就绪）：fail closed。超管仅在下方的平台级判定放行，未知端点对超管同样拒绝。
            return false;
        }

        if (!entry.IsPublic && httpContext.User.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var databaseAction = DatabaseMutationPermission.ForRoute(entry.RoutePath);
        if (databaseAction != null)
        {
            var requiredMenu = GameFrameX.Core.Const.MenuSeed.StableSeedId.Menu(databaseAction);
            if (!isSuperAdmin || !entry.IsPlatformScoped || entry.IsPublic || entry.IsAuthenticatedOnly
                || !HttpMethods.IsPost(httpContext.Request.Method) || !entry.BoundMenuIds.Contains(requiredMenu)
                || !(await systemMenuService.GetOwnMenuIdListAsync()).Contains(requiredMenu))
            {
                return false;
            }
            httpContext.Items[ApplicationMutationGuard.PlatformActionKey] = true;
            return true;
        }

        // 混合资源仍保留应用动作绑定；真实对象加载后由服务在副作用前选择平台、应用或个人所有者校验。
        if (httpContext.GetEndpoint()?.Metadata.GetMetadata<MixedScopedAttribute>() != null)
        {
            return true;
        }

        if (entry.IsPublic || entry.IsAuthenticatedOnly)
        {
            return true;
        }

        if (!entry.IsPlatformScoped)
        {
            // 关键逻辑：平台身份不传导到应用，超级管理员不走下方的超管放行，必须先过目标应用的成员授权。
            var applicationAuthorization = httpContext.RequestServices.GetRequiredService<ApplicationAuthorizationService>();
            long.TryParse(httpContext.User.FindFirst(ClaimConst.UserId)?.Value, out var userId);
            var decision = await applicationAuthorization.AuthorizeEndpointAsync(userId, isSuperAdmin, entry, ApplicationAuthorizationService.ReadRequestedApplicationId(httpContext.Request));
            switch (decision)
            {
                case ApplicationEndpointDecision.Allowed:
                    httpContext.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.AuthorizedApplicationKey] = ApplicationAuthorizationService.ReadRequestedApplicationId(httpContext.Request)!.Value;
                    httpContext.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.SourceModuleKey] = entry.RoutePath.Split('/')[1];
                    return true;
                case ApplicationEndpointDecision.ActionForbidden:
                    return false;
                case ApplicationEndpointDecision.ApplicationNotFound:
                    // 关键逻辑：与目标不存在逐字一致，不泄露未授权应用是否存在。
                    await WriteNotFoundAsync(httpContext);
                    return false;
            }
            return false;
        }

        // 平台身份只对显式平台端点生效。
        if (!isSuperAdmin)
        {
            var ownMenuIds = await systemMenuService.GetOwnMenuIdListAsync();
            if (!EndpointAuthorize.HasAnyBoundMenu(entry.BoundMenuIds, ownMenuIds))
                { return false; }
        }

        httpContext.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.PlatformActionKey] = true;
        return true;
    }

    /// <summary>
    /// 按当前请求语言使用与业务层相同的错误码文案写出 404 响应；响应一旦开始写出，后续的禁止访问处理不再覆盖。
    /// </summary>
    private static async Task WriteNotFoundAsync(DefaultHttpContext httpContext)
    {
        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
        // 与 MVC 业务异常使用同一 JSON 编码，避免无授权与目标不存在暴露不同的线缆表示。
        var jsonOptions = httpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;
        await httpContext.Response.WriteAsJsonAsync(HttpJsonResultData<object>.Error((int)CommonErrorCode.NotFound, ErrorLocalizer.Localize(CommonErrorCode.NotFound)), jsonOptions);
    }


    private static string? GetEndpointRouteTemplate(DefaultHttpContext httpContext)
    {
        return (httpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
    }
}
