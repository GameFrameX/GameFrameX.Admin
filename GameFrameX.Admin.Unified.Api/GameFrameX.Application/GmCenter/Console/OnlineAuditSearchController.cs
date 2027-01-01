using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Console;

public sealed class OnlineAuditSearchController : BaseController
{
    private readonly OnlineAuditSearchService _service;

    public OnlineAuditSearchController(OnlineAuditSearchService service)
    {
        _service = service;
    }

    /// <summary>本地按时间倒序、主键升序在数据库续读。远端声明跨页时间降序时，读过归并窗口的末秒即可停止；未声明时读取至耗尽。</summary>
    /// <param name="input">五维过滤（操作者/对象/作用域/命令类型/时间窗）+ keyset 游标 + 页大小。</param>
    [HttpPost]
    [DisplayName("统一审计检索分页")]
    [ApplicationReadAction]
    public Task<PageOnlineAuditSearchResponse> PageAsync([FromBody] PageOnlineAuditSearchRequest input)
    {
        return _service.PageAsync(input);
    }
}
