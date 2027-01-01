using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.AdvertisementReward.Dto;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Export;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.AdvertisementReward;

public sealed class GameAdvertisementRewardController : BaseController
{
    private readonly GameAdvertisementRewardService _service;

    public GameAdvertisementRewardController(GameAdvertisementRewardService service)
    {
        _service = service;
    }

    /// <summary>导出当前过滤条件下的账本列表（上限 1000 行；生成 Excel 文件）。</summary>
    [HttpPost]
    [DisplayName("导出广告奖励账本")]
    [ApplicationReadAction]
    [NonUnify]
    public Task<IActionResult> ExportAsync([FromBody] DataExportRequest<PageGameAdvertisementRewardEntityRequest> input)
    {
        return _service.ExportAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameAdvertisementRewardResponse>> PageAsync([FromBody] PageGameAdvertisementRewardEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAdvertisementRewardResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
