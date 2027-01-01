using GameFrameX.Core.Service.GameLoginConfiguration.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.GameLoginConfiguration;

/// <summary>当前应用的分包登录配置。</summary>
public sealed class GameLoginConfigurationController : BaseController
{
    private readonly GameLoginConfigurationService _service;

    public GameLoginConfigurationController(GameLoginConfigurationService service)
    {
        _service = service;
    }

    /// <summary>查询登录配置。</summary>
    [HttpPost]
    [DisplayName("查询登录配置")]
    public Task<GameLoginConfigurationListResponse> ListAsync()
    {
        return _service.ListAsync();
    }

    /// <summary>新增登录配置。</summary>
    [HttpPost]
    [DisplayName("新增登录配置")]
    public Task AddAsync([FromBody] GameLoginConfigurationSaveRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>编辑登录配置。</summary>
    [HttpPost]
    [DisplayName("编辑登录配置")]
    public Task UpdateAsync([FromBody] GameLoginConfigurationSaveRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除登录配置。</summary>
    [HttpPost]
    [DisplayName("删除登录配置")]
    public Task DeleteAsync([FromBody] GameLoginConfigurationDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>设置应用登录方式。</summary>
    [HttpPost]
    [DisplayName("设置应用登录方式")]
    public Task UpdatePolicyAsync([FromBody] GameLoginConfigurationPolicyUpdateRequest input)
    {
        return _service.UpdatePolicyAsync(input);
    }
}
