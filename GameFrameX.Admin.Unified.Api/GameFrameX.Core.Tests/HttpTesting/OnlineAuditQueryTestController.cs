using GameFrameX.Application.GmCenter.Console.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.HttpTesting;

[ApiController]
internal sealed class OnlineAuditQueryTestController : ControllerBase
{
    private readonly Func<OnlineAuditEventQueryRequest, IResult> handler;

    public OnlineAuditQueryTestController(Func<OnlineAuditEventQueryRequest, IResult> handler)
    {
        this.handler = handler;
    }

    [HttpPost("/query_online_audit_events")]
    public IResult Query([FromBody] OnlineAuditEventQueryRequest request)
    {
        return handler(request);
    }
}
