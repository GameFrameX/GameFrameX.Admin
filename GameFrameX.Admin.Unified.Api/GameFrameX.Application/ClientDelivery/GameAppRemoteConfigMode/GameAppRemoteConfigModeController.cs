using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GameAppRemoteConfigMode.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GameAppRemoteConfigMode;

public sealed class GameAppRemoteConfigModeController : BaseController
{
    private readonly GameAppRemoteConfigModeService _service;

    public GameAppRemoteConfigModeController(GameAppRemoteConfigModeService service)
    {
        _service = service;
    }

    /// <summary>
    /// 新增模式定义。
    /// 显式声明 AddAsync 方法，确保 Admin API 约定以强类型 GameFrameX.Application.ClientDelivery.GameAppRemoteConfigMode.Dto.AddGameAppRemoteConfigModeRequest 绑定参数，
    /// 避免继承的泛型 AddAsync 方法被解析为 dynamic/ExpandoObject 后在基类 (BaseAddRequest) 强转时抛 InvalidCastException。
    /// </summary>
    [HttpPost]
    [DisplayName("新增远程配置模式")]
    public Task<GameAppRemoteConfigModeResponse> AddAsync([FromBody] AddGameAppRemoteConfigModeRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameAppRemoteConfigModeRequest input)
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
    public Task<SqlSugarPagedList<GameAppRemoteConfigModeResponse>> PageAsync([FromBody] PageGameAppRemoteConfigModeRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameAppRemoteConfigModeResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
