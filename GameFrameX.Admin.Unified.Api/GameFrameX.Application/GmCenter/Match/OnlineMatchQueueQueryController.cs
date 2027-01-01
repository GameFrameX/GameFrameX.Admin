using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Match.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Match;

public sealed class OnlineMatchQueueQueryController : BaseController
{
    private readonly OnlineMatchQueueQueryService _service;

    public OnlineMatchQueueQueryController(OnlineMatchQueueQueryService service)
    {
        _service = service;
    }

    /// <summary>匹配队列总览查询：按 Mode/Region 维度返回队列深度、平均等待、吞吐快照，并标注 Online 侧 ServerTime。</summary>
    /// <param name="input">作用域（必填）+ 匹配模式/地区过滤。</param>
    [HttpPost]
    [DisplayName("匹配队列总览查询")]
    [ApplicationReadAction]
    public Task<OnlineMatchOverviewResponse> OverviewAsync([FromBody] OnlineMatchOverviewRequest input)
    {
        return _service.OverviewAsync(input);
    }
}
