using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.Services.Auth;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>会话入口仅接受游戏登录票据，校验后与机器接口共用订单核心。</summary>
[ApiController]
[SuppressMonitor]
[GameSessionLogin.LoginEndpoint]
[Route("api/GamePlayerOrder/[action]")]
public sealed class GamePlayerOrderSessionController : ControllerBase
{
    [HttpPost]
    public Task<IResult> CreateWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(GamePlayerOrderController.Create));
    }

    [HttpPost]
    public Task<IResult> QueryOrderWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(GamePlayerOrderController.QueryOrder));
    }

    [HttpPost]
    public Task<IResult> ListPendingOrdersWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(GamePlayerOrderController.ListPendingOrders));
    }

    private Task<IResult> ExecuteAsync(GamePlayerOrderSessionRequest request, string operation)
    {
        var accounts = HttpContext.RequestServices.GetRequiredService<GameSessionLogin>();
        return accounts.AuthorizePlayerAsync(HttpContext, request.PackageId, request.Channel,
            (identity, scope) => GamePlayerOrderController.ExecutePlayerOrderAsync(HttpContext, identity, scope, request, operation));
    }
}
