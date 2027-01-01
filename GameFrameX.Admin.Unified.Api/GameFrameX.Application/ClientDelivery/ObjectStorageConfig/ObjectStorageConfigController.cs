using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using GameFrameX.ObjectStorage.Abstract;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.ObjectStorageConfig;

[PlatformScoped]
public sealed class ObjectStorageConfigController : BaseController
{
    private readonly ObjectStorageConfigService _service;

    public ObjectStorageConfigController(ObjectStorageConfigService service)
    {
        _service = service;
    }

    /// <summary>新增配置。校验 Provider 已注册、规范化 ConfigJson；若启用则在事务内停用其它配置。</summary>
    [HttpPost]
    [DisplayName("新增对象存储配置")]
    public Task<ObjectStorageConfigResponse> AddAsync([FromBody] AddObjectStorageConfigRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新配置。Provider 必须与既有记录一致；ConfigJson 规范化（****** 沿用旧值）；启用时事务停用其它。</summary>
    [HttpPost]
    [DisplayName("更新对象存储配置")]
    public Task UpdateAsync([FromBody] UpdateObjectStorageConfigRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>获取所有支持的存储提供商清单。</summary>
    [ActionName("providers")]
    [HttpGet]
    [DisplayName("获取所有支持的存储提供商清单。")]
    public List<ObjectStorageProviderItem> GetProviders()
    {
        return _service.GetProviders();
    }

    /// <summary>获取指定提供商的配置字段 Schema。</summary>
    [ActionName("schema")]
    [HttpGet]
    [DisplayName("获取指定提供商的配置字段 Schema。")]
    public ObjectStorageConfigSchema GetSchema([FromQuery] string provider)
    {
        return _service.GetSchema(provider);
    }

    /// <summary>使用已保存配置测试连通性（不回显凭证）。</summary>
    [HttpGet]
    [DisplayName("使用已保存配置测试连通性（不回显凭证）。")]
    public Task<bool> TestConnectionAsync([FromQuery] BaseIdRequest input)
    {
        return _service.TestConnectionAsync(input);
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
    public Task<SqlSugarPagedList<ObjectStorageConfigResponse>> PageAsync([FromBody] PageObjectStorageConfigRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<ObjectStorageConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
