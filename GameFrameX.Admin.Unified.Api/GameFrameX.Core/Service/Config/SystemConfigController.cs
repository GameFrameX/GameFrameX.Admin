using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Config.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Config;

[PlatformScoped]
public sealed class SystemConfigController : BaseController
{
    private readonly SystemConfigService _service;

    public SystemConfigController(SystemConfigService service)
    {
        _service = service;
    }

    /// <summary>获取参数配置分页列表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取参数配置分页列表")]
    public Task<SqlSugarPagedList<SystemConfigResponse>> PageAsync([FromBody] PageConfigRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>获取参数配置列表</summary>
    [HttpGet]
    [DisplayName("获取参数配置列表")]
    [UsePermissionOf(nameof(PageAsync))]
    public Task<List<SystemConfigResponse>> ListAsync()
    {
        return _service.GetListAsync();
    }

    /// <summary>增加参数配置</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("增加参数配置")]
    public Task AddAsync([FromBody] AddConfigRequest input)
    {
        return _service.AddConfigAsync(input);
    }

    /// <summary>更新参数配置</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("更新参数配置")]
    public Task UpdateAsync([FromBody] UpdateConfigRequest input)
    {
        return _service.UpdateConfigAsync(input);
    }

    /// <summary>删除参数配置</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("删除参数配置")]
    public Task DeleteAsync([FromBody] DeleteConfigRequest input)
    {
        return _service.DeleteConfigAsync(input);
    }

    /// <summary>批量删除参数配置</summary>
    /// <param name="ids"></param>
    [HttpPost]
    [DisplayName("批量删除参数配置")]
    public Task BatchDeleteAsync([FromBody] List<long> ids)
    {
        return _service.BatchDeleteConfigAsync(ids);
    }

    /// <summary>获取参数配置详情</summary>
    [HttpGet]
    [DisplayName("获取参数配置详情")]
    public Task<SystemConfigResponse> DetailAsync([FromQuery] ConfigRequest input)
    {
        return _service.GetDetailAsync(input);
    }

    /// <summary>获取分组列表</summary>
    [HttpGet]
    [DisplayName("获取分组列表")]
    [UsePermissionOf(nameof(PageAsync))]
    public Task<List<string>> GroupListAsync()
    {
        return _service.GetGroupListAsync();
    }
}
