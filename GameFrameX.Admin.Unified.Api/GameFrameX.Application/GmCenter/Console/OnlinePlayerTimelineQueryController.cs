using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Console;

public sealed class OnlinePlayerTimelineQueryController : BaseController
{
    private readonly OnlinePlayerTimelineQueryService _service;

    public OnlinePlayerTimelineQueryController(OnlinePlayerTimelineQueryService service)
    {
        _service = service;
    }

    /// <summary>
    /// 玩家时间线查询：按 PlayerId 拉取跨域事件链（Session/匹配/对局/资产/社交/处罚），
    /// 支持事件分组过滤 + 时间窗 + 游标翻页；事件行与游标原值往返透传 Online。
    /// </summary>
    /// <param name="input">作用域（必填）+ 玩家 Id（必填）+ 分组过滤 + 时间窗 + 游标。</param>
    [HttpPost]
    [DisplayName("玩家时间线查询")]
    [ApplicationReadAction]
    public Task<OnlinePlayerTimelineResponse> QueryAsync([FromBody] OnlinePlayerTimelineRequest input)
    {
        return _service.QueryAsync(input);
    }
}
