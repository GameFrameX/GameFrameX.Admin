using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppRemoteConfigKey.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppRemoteConfigKey;

public sealed class GameAppRemoteConfigKeyController : BaseController
{
    private readonly GameAppRemoteConfigKeyService _service;

    public GameAppRemoteConfigKeyController(GameAppRemoteConfigKeyService service)
    {
        _service = service;
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameAppRemoteConfigKeyResponse> AddAsync([FromBody] AddGameAppRemoteConfigKeyRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAppRemoteConfigKeyRequest input)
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
    public Task<SqlSugarPagedList<GameAppRemoteConfigKeyResponse>> PageAsync([FromBody] PageGameAppRemoteConfigKeyRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppRemoteConfigKeyResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
