using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Social.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Social;

public sealed class OnlineMessageAuditQueryController : BaseController
{
    private readonly OnlineMessageAuditQueryService _service;

    public OnlineMessageAuditQueryController(OnlineMessageAuditQueryService service)
    {
        _service = service;
    }

    /// <summary>消息审计分页查询：过滤条件透传 Online，游标分页往返，展示前集中脱敏。</summary>
    /// <param name="input">作用域（必填）+ 频道/参与者/关键词/时间窗过滤 + 游标。</param>
    [HttpPost]
    [DisplayName("消息审计分页查询")]
    [ApplicationReadAction]
    public Task<OnlineMessageAuditPageResponse> PageAsync([FromBody] PageOnlineMessageAuditRequest input)
    {
        return _service.PageAsync(input);
    }
}
