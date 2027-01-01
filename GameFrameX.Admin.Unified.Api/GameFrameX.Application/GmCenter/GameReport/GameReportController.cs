using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.GameReport.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.GameReport;

public sealed class GameReportController : BaseController
{
    private readonly GameReportService _service;

    public GameReportController(GameReportService service)
    {
        _service = service;
    }

    /// <summary>录入举报：Status/HandlerId 服务端强制。</summary>
    [HttpPost]
    [DisplayName("新增举报")]
    public Task<GameReportResponse> AddAsync([FromBody] AddGameReportEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>关联处罚：仅 Confirmed 举报可关联；处罚必须存在；写 ResultPenaltyId + HandlerId，不自动创建处罚。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("关联举报处罚")]
    public Task LinkPenaltyAsync([FromBody] LinkPenaltyGameReportEntityRequest input)
    {
        return _service.LinkPenaltyAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameReportEntityRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除</summary>
    [HttpPost]
    [DisplayName("删除")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameReportResponse>> PageAsync([FromBody] PageGameReportEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameReportResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
