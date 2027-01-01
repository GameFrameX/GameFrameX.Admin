using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Match.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Match;

public sealed class OnlineMatchTicketQueryController : BaseController
{
    private readonly OnlineMatchTicketQueryService _service;

    public OnlineMatchTicketQueryController(OnlineMatchTicketQueryService service)
    {
        _service = service;
    }

    /// <summary>匹配失败原因分页查询：原因码/时间窗过滤 + 按原因码聚合摘要，游标翻页往返透传 Online。</summary>
    /// <param name="input">作用域（必填）+ 原因码/时间窗过滤 + 游标。</param>
    [HttpPost]
    [DisplayName("匹配失败原因分页查询")]
    [ApplicationReadAction]
    public Task<OnlineMatchFailurePageResponse> FailurePageAsync([FromBody] PageOnlineMatchFailureRequest input)
    {
        return _service.FailurePageAsync(input);
    }

    /// <summary>异常 Ticket 分页查询：按异常类别（长时间未分配/重复取消/孤儿）检索，游标翻页往返透传 Online。</summary>
    /// <param name="input">作用域（必填）+ 异常类别 + 游标。</param>
    [HttpPost]
    [DisplayName("异常Ticket分页查询")]
    [ApplicationReadAction]
    public Task<OnlineMatchAbnormalTicketPageResponse> AbnormalPageAsync([FromBody] PageOnlineMatchAbnormalTicketRequest input)
    {
        return _service.AbnormalPageAsync(input);
    }
}
