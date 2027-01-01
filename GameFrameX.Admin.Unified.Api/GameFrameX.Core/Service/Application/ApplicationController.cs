using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Application;

public sealed class ApplicationController : BaseController
{
    private readonly ApplicationService _service;

    public ApplicationController(ApplicationService service)
    {
        _service = service;
    }

    /// <summary>创建事务先按登录身份锁定并复核创建者账号，再锁定并复核内置管理员模板。创建者是后台级权限，当前操作者只取登录态；创建应用与授予创建者应用管理员角色在同一事务内完成。</summary>
    /// <remarks>Creates an application. Creating is a platform-level permission and the operator is taken from the login state only; the application and the creator's administrator membership are written in one transaction.</remarks>
    /// <param name="input">应用名称、编码与备注 / Application name, code and remark</param>
    [HttpPost]
    [DisplayName("创建应用")]
    [PlatformScoped]
    public Task<ApplicationResponse> AddAsync([FromBody] AddApplicationRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>查询本人已授权的应用列表。零授权返回空集合与总数零，不提供默认兜底应用。</summary>
    /// <remarks>Lists the applications the current account is authorized for. An account without any grant gets an empty list and a zero total; no fallback application is provided.</remarks>
    [HttpPost]
    [DisplayName("查询本人已授权应用列表")]
    [AuthenticatedOnly]
    public Task<MyApplicationListResponse> MyListAsync()
    {
        return _service.MyListAsync();
    }

    /// <summary>设置当前应用内所有分包共享的登录方式与微信凭据来源。</summary>
    [HttpPost]
    [DisplayName("设置应用登录方式")]
    public Task UpdateLoginSettingsAsync([FromBody] ApplicationLoginSettingsUpdateRequest input)
    {
        return _service.UpdateLoginSettingsAsync(input);
    }
}
