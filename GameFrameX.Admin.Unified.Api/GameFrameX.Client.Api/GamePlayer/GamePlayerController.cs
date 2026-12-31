using GameFrameX.Client.Api.GamePlayer.Dto;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Logging;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Client.Api.GamePlayer;

/// <summary>角色身份和区服归属只取自玩家会话及服务端配置。</summary>
[ApiController]
[GameSessionLogin.LoginEndpoint]
[SuppressMonitor]
[PlayerRequestValidation]
[Route("api/GamePlayer/[action]")]
public sealed class GamePlayerController : ControllerBase
{
    private readonly GamePlayerSessionService players;

    public GamePlayerController(GamePlayerSessionService players)
    {
        this.players = players;
    }

    [HttpPost]
    public Task<IResult> List([FromBody] GamePlayerRequest request)
    {
        return players.ListAsync(HttpContext, request);
    }

    [HttpPost]
    public Task<IResult> Register([FromBody] GamePlayerRequest request)
    {
        return players.RegisterAsync(HttpContext, request);
    }

    [HttpPost]
    public Task<IResult> Login([FromBody] GamePlayerRequest request)
    {
        return players.LoginAsync(HttpContext, request);
    }

    [HttpPost]
    public Task<IResult> Get([FromBody] GamePlayerRequest request)
    {
        return players.GetAsync(HttpContext, request);
    }

    [HttpPost]
    public Task<IResult> ChangeName([FromBody] GamePlayerChangeNameRequest request)
    {
        return players.ChangeNameAsync(HttpContext, request);
    }
}
