using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Core.Service.User;

namespace GameFrameX.Core.Service.Application;

/// <summary>为已认证 Admin 请求返回授权变更指纹。PostgreSQL 从主库读取已提交的代次，权限变更回滚时保持原值。</summary>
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
            var db = services.GetRequiredService<ISqlSugarClient>();
            string state;
            if (db.CurrentConnectionConfig.DbType == global::SqlSugar.DbType.PostgreSQL)
            {
                var revision = await db.Ado.GetLongAsync(AuthorizationRevisionSchema.ReadSql);
                state = $"{user}|{revision}";
            }
            else
            {
                var menus = await services.GetRequiredService<GlobalMenuService>().GetOwnMenuIdListAsync();
                var applications = await new ApplicationAuthorizationService(db).GetAccessibleApplicationIdsAsync(user);
                state = string.Join(",", applications.Order()) + "|" + string.Join(",", menus.Order());
            }
            http.Response.Headers[HeaderName] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
        }
        await _next(http);
    }
}
