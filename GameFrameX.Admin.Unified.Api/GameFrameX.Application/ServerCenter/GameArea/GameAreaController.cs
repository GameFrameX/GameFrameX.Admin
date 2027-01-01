using GameFrameX.Core.Service;
using GameFrameX.Application.ServerCenter.GameArea.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ServerCenter.GameArea;

public sealed class GameAreaController : BaseController
{
    private readonly GameAreaService _service;

    public GameAreaController(GameAreaService service)
    {
        _service = service;
    }

    /// <summary>详情：绕过全局过滤器读取（禁用区服 IsEnabled=false 会被 ISafeEnabledFilter 隐藏，详情页必须可见）。</summary>
    [HttpGet]
    [DisplayName("区服详情")]
    [ApplicationReadAction]
    public Task<GameAreaResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>删除游戏区服</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("删除游戏区服")]
    public Task DisableDeleteAsync([FromBody] BaseIdRequest input)
    {
        return _service.DisableDeleteAsync(input);
    }

    /// <summary>游戏区服开服</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("游戏区服开服")]
    public Task OpenAsync([FromBody] BaseIdRequest input)
    {
        return _service.OpenAsync(input);
    }

    /// <summary>停止游戏区服</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("停止游戏区服")]
    public Task StopAsync([FromBody] BaseIdRequest input)
    {
        return _service.StopAsync(input);
    }

    /// <summary>重启游戏区服</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("重启游戏区服")]
    public Task RestartAsync([FromBody] BaseIdRequest input)
    {
        return _service.RestartAsync(input);
    }

    /// <summary>获取选择器列表</summary>
    [HttpPost]
    [DisplayName("获取选择器列表")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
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

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameAreaResponse> AddAsync([FromBody] AddGameAreaEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAreaEntityRequest input)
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
    public Task<SqlSugarPagedList<GameAreaResponse>> PageAsync([FromBody] PageGameAreaEntityRequest input)
    {
        return _service.PageAsync(input);
    }
}
