using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.User;

namespace GameFrameX.Core.Service.Application;

/// <summary>为已认证 Admin 请求返回授权变更指纹。按当前账号可访问的应用和有效菜单计算，授权恢复后指纹也随之恢复。</summary>
public sealed class ApplicationAuthorizationVersionMiddleware
{
    public const string HeaderName = "X-Authorization-Version";
    private readonly RequestDelegate _next;

    public ApplicationAuthorizationVersionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true && http.Request.Path.StartsWithSegments("/api"))
        {
            var services = http.RequestServices;
            var user = services.GetRequiredService<CurrentUserContext>().UserId;
            var db = services.GetRequiredService<ISqlSugarClient>();
            var menus = await services.GetRequiredService<GlobalMenuService>().GetOwnMenuIdListAsync();
            var applications = await new ApplicationAuthorizationService(db).GetAccessibleApplicationIdsAsync(user);
            var state = $"{user}|{string.Join(",", applications.Order())}|{string.Join(",", menus.Order())}";

            http.Response.Headers[HeaderName] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
        }

        await _next(http);
    }
}