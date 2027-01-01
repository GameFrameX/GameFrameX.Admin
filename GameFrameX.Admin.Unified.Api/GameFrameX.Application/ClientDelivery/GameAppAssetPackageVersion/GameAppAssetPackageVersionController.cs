using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersion.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersion;

public sealed class GameAppAssetPackageVersionController : BaseController
{
    private readonly GameAppAssetPackageVersionService _service;

    public GameAppAssetPackageVersionController(GameAppAssetPackageVersionService service)
    {
        _service = service;
    }

    /// <summary>获取当前分包下可选的资源版本列表。</summary>
    [HttpPost]
    [DisplayName("查询资源包版本选项")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] PageGameAppAssetPackageVersionSelectRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>回退资源包版本</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("回退资源包版本")]
    public Task ReturnAsync([FromBody] GameAppAssetPackageVersionReturnByIdRequest input)
    {
        return _service.ReturnAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameAppAssetPackageVersionResponse> AddAsync([FromBody] AddGameAppAssetPackageVersionRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAppAssetPackageVersionRequest input)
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
    public Task<SqlSugarPagedList<GameAppAssetPackageVersionResponse>> PageAsync([FromBody] PageGameAppAssetPackageVersionRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppAssetPackageVersionResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
