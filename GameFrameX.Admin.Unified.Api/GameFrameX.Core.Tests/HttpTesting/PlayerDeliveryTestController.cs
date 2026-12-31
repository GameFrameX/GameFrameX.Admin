using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.HttpTesting;

[ApiController]
internal sealed class PlayerDeliveryTestController : ControllerBase
{
    private readonly RequestDelegate handler;

    public PlayerDeliveryTestController(RequestDelegate handler)
    {
        this.handler = handler;
    }

    [HttpPost("/game/api/req_player_send_item")]
    public Task Receive()
    {
        return handler(HttpContext);
    }
}
