using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.User;

namespace GameFrameX.Core.Service.Application;

/// <summary>为已认证 Admin API 响应生成当前主体的授权版本，涵盖可选应用和当前应用的菜单动作。</summary>
public sealed class ApplicationAuthorizationVersionMiddleware
{
    public const string HeaderName = "X-Authorization-Version";
    private readonly RequestDelegate _next;

    public ApplicationAuthorizationVersionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true && http.Request.Path.StartsWithSegments("/api"))
        {
            var services = http.RequestServices;
            var user = services.GetRequiredService<CurrentUserContext>().UserId;
            var menus = await services.GetRequiredService<GlobalMenuService>().GetOwnMenuIdListAsync();
            var applications = await new ApplicationAuthorizationService(services.GetRequiredService<ISqlSugarClient>()).GetAccessibleApplicationIdsAsync(user);
            var state = string.Join(",", applications.Order()) + "|" + string.Join(",", menus.Order());
            http.Response.Headers[HeaderName] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
        }
        await _next(http);
    }
}
