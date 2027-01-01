using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Social.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Social;

public sealed class OnlineReportCaseController : BaseController
{
    private readonly OnlineReportCaseService _service;

    public OnlineReportCaseController(OnlineReportCaseService service)
    {
        _service = service;
    }

    /// <summary>举报案件分页查询：过滤条件透传 Online，游标分页往返。</summary>
    /// <param name="input">作用域（必填）+ 案件过滤条件 + 游标。</param>
    [HttpPost]
    [DisplayName("举报案件分页查询")]
    [ApplicationReadAction]
    public Task<OnlineReportCasePageResponse> PageAsync([FromBody] PageOnlineReportCaseRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>
    /// 处置举报案件：按决策分派三步流（事实源 → 联动 → 通知/回写），任一步失败不静默——落审计并在响应中呈现。
    ///
    /// 决策语义：Dismiss（驳回，不写事实源）/ Warn（警告通知，不写事实源）/ Mute / Ban（写处罚事实源并联动 Online 运行时）/
    /// ForwardPenalty（转交处罚流程人工跟进，案件转 Handling，不自动写事实源）。
    /// </summary>
    /// <param name="input">案件作用域 + 决策 + 原因（+ Mute/Ban 时长与被举报人）。</param>
    [HttpPost]
    [DisplayName("处置举报案件")]
    public Task<OnlineReportHandleResponse> HandleAsync([FromBody] OnlineReportHandleRequest input)
    {
        return _service.HandleAsync(input);
    }
}
