using GameFrameX.Core.Service;
using GameFrameX.Application.NoticeCenter.GameRewardTemplateGroup.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.NoticeCenter.GameRewardTemplateGroup;

public sealed class GameRewardTemplateGroupController : BaseController
{
    private readonly GameRewardTemplateGroupService _service;

    public GameRewardTemplateGroupController(GameRewardTemplateGroupService service)
    {
        _service = service;
    }

    [HttpPost]
    [DisplayName("查询奖励模板分组选项")]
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
    public Task<GameRewardTemplateGroupResponse> AddAsync([FromBody] AddGameRewardTemplateGroupEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameRewardTemplateGroupEntityRequest input)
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
    public Task<SqlSugarPagedList<GameRewardTemplateGroupResponse>> PageAsync([FromBody] PageGameRewardTemplateGroupEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameRewardTemplateGroupResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
