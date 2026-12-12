using System.Security.Claims;
using System.Text.Encodings.Web;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.PlatformJwt;
using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 管线测试用的登录态方案：以测试请求头还原已通过令牌校验的登录身份（账号Id、账号类型与登录模式声明），不承担令牌密码学校验。
/// 未携带测试请求头时不产生身份，由同一授权策略内的真实 JWT Bearer 方案接手。
/// </summary>
internal sealed class TestAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApplicationAuthorizationTest";
    public const string UserHeader = "X-Test-User";
    public const string SuperAdministratorHeader = "X-Test-SuperAdmin";
    public const string LoginModeHeader = "X-Test-LoginMode";

    public TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var userId = Request.Headers[UserHeader];
        if (userId.Count != 1 || !long.TryParse(userId[0], out var id))
        {
            return AuthenticateResult.NoResult();
        }

        var accountType = Request.Headers[SuperAdministratorHeader].Count == 1
            ? AccountTypeEnum.SuperAdmin
            : AccountTypeEnum.SystemAdmin;
        var claims = new List<Claim>
        {
            new(ClaimConst.UserId, id.ToString()),
            new(ClaimConst.AccountType, ((int)accountType).ToString()),
        };
        // 与真实签发身份保持相同的令牌版本声明，继续接受宿主的版本校验。
        var settings = await Context.RequestServices.GetRequiredService<PlatformJwtRuntimeProvider>().GetRequiredSettingsAsync();
        claims.Add(new Claim(PlatformJwtConfigConstants.TokenVersionClaim, settings.TokenVersion.ToString()));
        var loginMode = Request.Headers[LoginModeHeader];
        if (loginMode.Count == 1)
        {
            claims.Add(new Claim(ClaimConst.LoginMode, loginMode[0]!));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // 刷新令牌路径可能已写出主体失效响应，与真实 Bearer challenge 一样保留已开始的响应。
        if (!Response.HasStarted)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
        }
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        // 已写出的 401/404 不可覆盖；未开始的响应交真实 Bearer 处理器补齐统一信封。
        if (!Response.HasStarted)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
        }
        return Task.CompletedTask;
    }
}
