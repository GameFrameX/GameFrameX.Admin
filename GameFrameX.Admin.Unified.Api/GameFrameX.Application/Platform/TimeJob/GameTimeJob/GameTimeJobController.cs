using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.TimeJob.GameTimeJob;

public sealed class GameTimeJobController : BaseController
{
    private readonly GameTimeJobService _service;

    public GameTimeJobController(GameTimeJobService service)
    {
        _service = service;
    }

    /// <summary>手动任务显式写入已授权应用与发起账号，关联邮件必须同应用。</summary>
    [HttpPost]
    [DisplayName("新增定时任务")]
    public Task<GameTimeJobResponse> AddAsync([FromBody] AddGameTimeJobEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>修改仅限已授权应用；指令行按乐观锁更新，递增版本以更新后的最新行为准随新指令一起提交。</summary>
    [HttpPost]
    [DisplayName("更新定时任务")]
    public Task UpdateAsync([FromBody] UpdateGameTimeJobEntityRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除前核对持久化归属，跨应用不会影响调度行。</summary>
    [HttpPost]
    [DisplayName("删除定时任务")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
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

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameTimeJobResponse>> PageAsync([FromBody] PageGameTimeJobEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameTimeJobResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
