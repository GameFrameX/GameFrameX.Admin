using GameFrameX.Core.Service;
using GameFrameX.Application.CommerceCenter.GameRedeemCodeChannel.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.CommerceCenter.GameRedeemCodeChannel;

public sealed class GameRedeemCodeChannelController : BaseController
{
    private readonly GameRedeemCodeChannelService _service;

    public GameRedeemCodeChannelController(GameRedeemCodeChannelService service)
    {
        _service = service;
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
    public Task<GameRedeemCodeChannelResponse> AddAsync([FromBody] AddGameRedeemCodeChannelEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameRedeemCodeChannelEntityRequest input)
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
    public Task<SqlSugarPagedList<GameRedeemCodeChannelResponse>> PageAsync([FromBody] PageGameRedeemCodeChannelEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameRedeemCodeChannelResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
