using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppPackage;

public sealed class GameAppPackageController : BaseController
{
    private readonly GameAppPackageService _service;

    public GameAppPackageController(GameAppPackageService service)
    {
        _service = service;
    }

    /// <summary>获取分包选择器列表。</summary>
    [HttpPost]
    [DisplayName("查询应用包选项")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>新增分包</summary>
    [HttpPost]
    [DisplayName("新增应用包")]
    public Task<GameAppPackageResponse> AddAsync([FromBody] AddGameAppPackageRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新分包</summary>
    [HttpPost]
    [DisplayName("更新应用包")]
    public Task UpdateAsync([FromBody] UpdateGameAppPackageRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>获取主库启用分包列表</summary>
    [HttpGet]
    [DisplayName("获取主库启用分包列表")]
    public Task<List<GameAppPackageListResponse>> ListAsync()
    {
        return _service.ListAsync();
    }

    /// <summary>启用或停用分包</summary>
    [HttpPost]
    [DisplayName("启用或停用分包")]
    public Task SetStatusAsync([FromBody] SetGameAppPackageStatusRequest input)
    {
        return _service.SetStatusAsync(input);
    }

    /// <summary>设置默认分包</summary>
    [HttpPost]
    [DisplayName("设置默认分包")]
    public Task SetDefaultAsync([FromBody] BaseIdRequest input)
    {
        return _service.SetDefaultAsync(input);
    }

    /// <summary>删除分包</summary>
    [HttpPost]
    [DisplayName("删除应用包")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>获取选择器列表（字符串 ID）</summary>
    [HttpPost]
    [DisplayName("获取选择器列表（字符串 ID）")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageStringResponse>> SelectStringAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectStringAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameAppPackageResponse>> PageAsync([FromBody] PageGameAppPackageRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppPackageResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
