using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppRemoteConfig.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppRemoteConfig;

public sealed class GameAppRemoteConfigController : BaseController
{
    private readonly GameAppRemoteConfigService _service;

    public GameAppRemoteConfigController(GameAppRemoteConfigService service)
    {
        _service = service;
    }

    /// <summary>
    /// 经 Online 统一下发当前远程配置（来源 change C343 / vault:C8 S7.7）：转调 OnlineLiveOpsDispatchService 单一入口（publishRemoteConfig 通道），
    /// 来源类型固定注入 RemoteConfig，存在性 / 区服校验在单一入口完成。
    /// </summary>
    [HttpPost]
    [DisplayName("经Online统一下发")]
    public Task<OnlineLiveOpsDispatchResponse> DispatchOnlineAsync([FromBody] OnlineLiveOpsSourceDispatchRequest input)
    {
        return _service.DispatchOnlineAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameAppRemoteConfigResponse> AddAsync([FromBody] AddGameAppRemoteConfigRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAppRemoteConfigRequest input)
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
    public Task<SqlSugarPagedList<GameAppRemoteConfigResponse>> PageAsync([FromBody] PageGameAppRemoteConfigRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppRemoteConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
