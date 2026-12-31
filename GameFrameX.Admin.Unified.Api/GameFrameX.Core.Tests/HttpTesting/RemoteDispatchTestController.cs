using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.HttpTesting;

[ApiController]
internal sealed class RemoteDispatchTestController : ControllerBase
{
    private readonly RequestDelegate handler;

    public RemoteDispatchTestController(RequestDelegate handler)
    {
        this.handler = handler;
    }

    [HttpPost("/{**path}")]
    public Task Receive()
    {
        return handler(HttpContext);
    }
}
