using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.Services.Auth;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Client.Api.GameAccount;

/// <summary>游戏登录和订单授权共用凭证验证入口。</summary>
[ApiController]
[SuppressMonitor]
[GameSessionLogin.LoginEndpoint]
[Route("api/GameAccount/[action]")]
public sealed class GameAccountSessionController : ControllerBase
{
    [HttpPost]
    public Task<IResult> Login([FromBody] GameAccountLoginRequest request, [FromServices] GameSessionLogin accounts)
    {
        return accounts.LoginAsync(HttpContext, request);
    }
}
