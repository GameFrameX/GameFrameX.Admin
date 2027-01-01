using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.PlatformLogging.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.PlatformLogging;

[PlatformScoped]
public sealed class PlatformLoggingConfigController : BaseController
{
    private readonly PlatformLoggingConfigService _service;

    public PlatformLoggingConfigController(PlatformLoggingConfigService service)
    {
        _service = service;
    }

    /// <summary>获取平台日志配置详情。ES ServerUris 元素统一掩码为 `"***"`，仅保留数量。</summary>
    [HttpPost]
    [DisplayName("获取平台日志配置详情")]
    public Task<PlatformLoggingConfigResponse> DetailAsync()
    {
        return _service.DetailAsync();
    }

    /// <summary>保存平台日志配置。ES ServerUris 全为掩码占位时保留库内原值；CAS 乐观锁冲突重试；成功后刷新同 Host 快照。</summary>
    [HttpPost]
    [DisplayName("更新平台日志配置")]
    [SqlSugarTransaction]
    public Task UpdateAsync([FromBody] PlatformLoggingConfigUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }
}
