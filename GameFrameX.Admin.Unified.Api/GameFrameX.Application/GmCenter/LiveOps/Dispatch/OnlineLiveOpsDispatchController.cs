using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.LiveOps.Dispatch;

public sealed class OnlineLiveOpsDispatchController : BaseController
{
    private readonly OnlineLiveOpsDispatchService _service;

    public OnlineLiveOpsDispatchController(OnlineLiveOpsDispatchService service)
    {
        _service = service;
    }

    /// <summary>统一下发运营事件（五类来源单一入口）。校验序与来源路由表见类注释。</summary>
    /// <param name="input">下发输入。</param>
    [HttpPost]
    [DisplayName("统一下发运营事件")]
    public Task<OnlineLiveOpsDispatchResponse> DispatchAsync([FromBody] OnlineLiveOpsDispatchRequest input)
    {
        return _service.DispatchAsync(input);
    }
}
