using GameFrameX.Core.Service;
using GameFrameX.Application.CommerceCenter.GameRedeemCodeUseRecord.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.CommerceCenter.GameRedeemCodeUseRecord;

public sealed class GameRedeemCodeUseRecordController : BaseController
{
    private readonly GameRedeemCodeUseRecordService _service;

    public GameRedeemCodeUseRecordController(GameRedeemCodeUseRecordService service)
    {
        _service = service;
    }

    /// <summary>获取区服下拉列表（AreaId 外键关联）</summary>
    [HttpGet]
    [DisplayName("获取区服下拉列表（AreaId 外键关联）")]
    [UsePermissionOf(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> GameAreaEntityAreaIdDropdownAsync()
    {
        return _service.GameAreaEntityAreaIdDropdownAsync();
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameRedeemCodeUseRecordResponse> AddAsync([FromBody] AddGameRedeemCodeUseRecordEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameRedeemCodeUseRecordEntityRequest input)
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
    public Task<SqlSugarPagedList<GameRedeemCodeUseRecordResponse>> PageAsync([FromBody] PageGameRedeemCodeUseRecordEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameRedeemCodeUseRecordResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
