using GameFrameX.Core.Service;
using GameFrameX.Application.NoticeCenter.GameRewardTemplate.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.NoticeCenter.GameRewardTemplate;

public sealed class GameRewardTemplateController : BaseController
{
    private readonly GameRewardTemplateService _service;

    public GameRewardTemplateController(GameRewardTemplateService service)
    {
        _service = service;
    }

    /// <summary>获取主库中启用的奖励模板。</summary>
    [HttpPost]
    [DisplayName("查询奖励模板选项")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>复制当前模板奖励快照。业务侧应保存返回的 JSON 快照，而不是运行时引用模板。</summary>
    [HttpPost]
    [DisplayName("复制奖励模板快照")]
    public Task<GameRewardTemplateSnapshotResponse> CopySnapshotAsync([FromBody] GameRewardTemplateSnapshotRequest input)
    {
        return _service.CopySnapshotAsync(input);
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
    public Task<GameRewardTemplateResponse> AddAsync([FromBody] AddGameRewardTemplateEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameRewardTemplateEntityRequest input)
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
    public Task<SqlSugarPagedList<GameRewardTemplateResponse>> PageAsync([FromBody] PageGameRewardTemplateEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameRewardTemplateResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
