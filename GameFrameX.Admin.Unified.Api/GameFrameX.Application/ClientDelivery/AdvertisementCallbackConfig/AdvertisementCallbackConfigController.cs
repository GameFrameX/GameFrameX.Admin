using GameFrameX.Core.Service;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig;

public sealed class AdvertisementCallbackConfigController : BaseController
{
    private readonly AdvertisementCallbackConfigService _service;

    public AdvertisementCallbackConfigController(AdvertisementCallbackConfigService service)
    {
        _service = service;
    }

    /// <summary>取得当前应用已授权广告配置动作的字段描述，返回元数据前实时验证该独立入口权限。</summary>
    [ActionName("schema")]
    [HttpGet]
    [DisplayName("取得当前应用已授权广告配置动作的字段描述，返回元数据前实时验证该独立入口权限。")]
    public Task<AdvertisementCallbackConfigSchema?> GetSchemaAsync([FromQuery] string provider)
    {
        return _service.GetSchemaAsync(provider);
    }

    /// <summary>取得广告 Provider 清单；平台身份不能代替当前应用的清单动作授权。</summary>
    [ActionName("providers")]
    [HttpGet]
    [DisplayName("取得广告 Provider 清单；平台身份不能代替当前应用的清单动作授权。")]
    public Task<List<AdvertisementCallbackProviderItem>> GetProvidersAsync()
    {
        return _service.GetProvidersAsync();
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<AdvertisementCallbackConfigResponse> AddAsync([FromBody] AddAdvertisementCallbackConfigRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateAdvertisementCallbackConfigRequest input)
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
    public Task<SqlSugarPagedList<AdvertisementCallbackConfigResponse>> PageAsync([FromBody] PageAdvertisementCallbackConfigRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<AdvertisementCallbackConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
