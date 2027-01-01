using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.OpenAccess.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.OpenAccess;

[PlatformScoped]
public sealed class SystemOpenAccessController : BaseController
{
    private readonly SystemOpenAccessService _service;

    public SystemOpenAccessController(SystemOpenAccessService service)
    {
        _service = service;
    }

    /// <summary>获取开放接口身份分页列表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取开放接口身份分页列表")]
    public Task<SqlSugarPagedList<OpenAccessResponse>> PageAsync([FromBody] PageOpenAccessRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>增加开放接口身份</summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("增加开放接口身份")]
    public Task AddOpenAccessAsync([FromBody] AddOpenAccessRequest input)
    {
        return _service.AddOpenAccessAsync(input);
    }

    /// <summary>更新开放接口身份</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新开放接口身份")]
    public Task UpdateOpenAccessAsync([FromBody] UpdateOpenAccessRequest input)
    {
        return _service.UpdateOpenAccessAsync(input);
    }

    /// <summary>删除开放接口身份</summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除开放接口身份")]
    public Task DeleteOpenAccessAsync([FromBody] DeleteOpenAccessRequest input)
    {
        return _service.DeleteOpenAccessAsync(input);
    }

    /// <summary>创建密钥</summary>
    [HttpPost]
    [DisplayName("创建密钥")]
    public Task<HttpJsonResultData<SecretCreateResponse>> CreateSecretAsync()
    {
        return _service.CreateSecretAsync();
    }
}
