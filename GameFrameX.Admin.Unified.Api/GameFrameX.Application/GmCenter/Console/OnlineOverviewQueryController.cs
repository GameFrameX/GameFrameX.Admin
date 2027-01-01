using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Console;

public sealed class OnlineOverviewQueryController : BaseController
{
    private readonly OnlineOverviewQueryService _service;

    public OnlineOverviewQueryController(OnlineOverviewQueryService service)
    {
        _service = service;
    }

    /// <summary>
    /// 在线总览快照查询：在线玩家数 / Session 数 / 匹配队列概况 / 进行中对局数 / 重连率 + Online 侧快照时间。
    ///
    /// 缺快照字段即缺省呈现（Online 侧返回什么呈现什么），Admin 不做本地聚合或推断补齐。
    /// </summary>
    /// <param name="input">作用域（必填）。</param>
    [HttpPost]
    [DisplayName("在线总览快照查询")]
    [ApplicationReadAction]
    public Task<OnlineOverviewResponse> SnapshotAsync([FromBody] OnlineOverviewRequest input)
    {
        return _service.SnapshotAsync(input);
    }
}
