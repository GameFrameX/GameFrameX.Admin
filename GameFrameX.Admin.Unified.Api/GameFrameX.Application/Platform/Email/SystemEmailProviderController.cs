using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Email.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Email;

[PlatformScoped]
public sealed class SystemEmailProviderController : BaseController
{
    private readonly SystemEmailProviderService _service;

    public SystemEmailProviderController(SystemEmailProviderService service)
    {
        _service = service;
    }

    /// <summary>
    /// 受权限控制的测试发送接口。
    ///
    /// 按当前 `Id` 读取配置，缺凭据或发送失败返回明确错误，不向 API 输出敏感字段。
    /// </summary>
    [ActionName("sendTest")]
    [HttpPost]
    [DisplayName("受权限控制的测试发送接口。\n\n按当前 `Id` 读取配置，缺凭据或发送失败返回明确错误，不向 API 输出敏感字段。")]
    public Task<bool> SendTestEmailAsync([FromBody] SystemEmailProviderTestSendRequest input)
    {
        return _service.SendTestEmailAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<SystemEmailProviderResponse> AddAsync([FromBody] AddSystemEmailProviderRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateSystemEmailProviderRequest input)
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
    public Task<SqlSugarPagedList<SystemEmailProviderResponse>> PageAsync([FromBody] PageSystemEmailProviderRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<SystemEmailProviderResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
