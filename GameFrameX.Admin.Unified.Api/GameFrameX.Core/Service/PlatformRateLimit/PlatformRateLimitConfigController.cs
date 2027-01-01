using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.PlatformRateLimit.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.PlatformRateLimit;

[PlatformScoped]
public sealed class PlatformRateLimitConfigController : BaseController
{
    private readonly PlatformRateLimitConfigService _service;

    public PlatformRateLimitConfigController(PlatformRateLimitConfigService service)
    {
        _service = service;
    }

    /// <summary>获取平台限流配置详情。</summary>
    [HttpPost]
    [DisplayName("获取平台限流配置详情")]
    public Task<PlatformRateLimitConfigResponse> DetailAsync()
    {
        return _service.DetailAsync();
    }

    /// <summary>保存平台限流配置。每次成功保存都会递增版本，使后续请求切换到新的 limiter 分区。</summary>
    [HttpPost]
    [DisplayName("更新平台限流配置")]
    [SqlSugarTransaction]
    public Task UpdateAsync([FromBody] PlatformRateLimitConfigUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }
}
