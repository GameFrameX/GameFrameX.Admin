using GameFrameX.Core.Service;
using GameFrameX.Application.PlayerCenter.GamePlayer.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.PlayerCenter.GamePlayer;

public sealed class GamePlayerController : BaseController
{
    private readonly GamePlayerService _service;

    public GamePlayerController(GamePlayerService service)
    {
        _service = service;
    }

    /// <summary>分页查询游戏角色（含 PlayerId 回填）</summary>
    [HttpPost]
    [DisplayName("分页查询游戏角色")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GamePlayerPageResponse>> PageAsync([FromBody] GamePlayerPageRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>更新游戏角色</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("更新游戏角色")]
    public Task UpdateAsync([FromBody] GamePlayerUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>更新游戏角色为沙盒用户</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("更新游戏角色为沙盒用户")]
    public Task UpdateToSandBoxAsync([FromBody] GamePlayerUpdateRequest input)
    {
        return _service.UpdateToSandBoxAsync(input);
    }

    /// <summary>更新游戏角色为非沙盒用户</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("更新游戏角色为非沙盒用户")]
    public Task UpdateToUnSandBoxAsync([FromBody] GamePlayerUpdateRequest input)
    {
        return _service.UpdateToUnSandBoxAsync(input);
    }

    /// <summary>同步游戏角色</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("同步游戏角色")]
    public Task SyncAsync([FromBody] GamePlayerUpdateRequest input)
    {
        return _service.SyncAsync(input);
    }

    /// <summary>获取游戏角色</summary>
    [HttpGet]
    [DisplayName("查看游戏角色详情")]
    [ApplicationReadAction]
    public Task<GamePlayerPageResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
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
    public Task<GamePlayerPageResponse> AddAsync([FromBody] GamePlayerCreateRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>删除</summary>
    [HttpPost]
    [DisplayName("删除")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }
}
