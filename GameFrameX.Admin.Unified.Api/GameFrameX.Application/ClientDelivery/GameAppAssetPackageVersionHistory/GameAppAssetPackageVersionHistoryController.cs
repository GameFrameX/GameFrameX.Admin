using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersionHistory.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersionHistory;

public sealed class GameAppAssetPackageVersionHistoryController : BaseController
{
    private readonly GameAppAssetPackageVersionHistoryService _service;

    public GameAppAssetPackageVersionHistoryController(GameAppAssetPackageVersionHistoryService service)
    {
        _service = service;
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameAppAssetPackageVersionHistoryResponse>> PageAsync([FromBody] PageGameAppAssetPackageVersionHistoryRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppAssetPackageVersionHistoryResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
