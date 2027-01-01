using MachineController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Core.Service;
using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.Services.Auth;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Client.Api.GamePlayerOrder.Session;

/// <summary>会话入口仅接受游戏登录票据，校验后与机器接口共用订单核心。</summary>
[SuppressMonitor]
[GameSessionLogin.LoginEndpoint]
public sealed class GamePlayerOrderController : BaseController
{
    [HttpPost]
    public Task<IResult> CreateWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(MachineController.Create));
    }

    [HttpPost]
    public Task<IResult> QueryOrderWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(MachineController.QueryOrder));
    }

    [HttpPost]
    public Task<IResult> ListPendingOrdersWithSession([FromBody] GamePlayerOrderSessionRequest request)
    {
        return ExecuteAsync(request, nameof(MachineController.ListPendingOrders));
    }

    private Task<IResult> ExecuteAsync(GamePlayerOrderSessionRequest request, string operation)
    {
        var accounts = HttpContext.RequestServices.GetRequiredService<GameSessionLogin>();
        return accounts.AuthorizePlayerAsync(HttpContext, request.PackageId, request.Channel,
            (identity, scope) => MachineController.ExecutePlayerOrderAsync(HttpContext, identity, scope, request, operation));
    }
}