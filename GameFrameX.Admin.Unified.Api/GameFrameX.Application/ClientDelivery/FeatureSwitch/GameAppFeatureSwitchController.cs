using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.FeatureSwitch.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.FeatureSwitch;

public sealed class GameAppFeatureSwitchController : BaseController
{
    private readonly GameAppFeatureSwitchService _service;

    public GameAppFeatureSwitchController(GameAppFeatureSwitchService service)
    {
        _service = service;
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameAppFeatureSwitchResponse> AddAsync([FromBody] AddGameAppFeatureSwitchRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAppFeatureSwitchRequest input)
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
    public Task<SqlSugarPagedList<GameAppFeatureSwitchResponse>> PageAsync([FromBody] PageGameAppFeatureSwitchRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppFeatureSwitchResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
