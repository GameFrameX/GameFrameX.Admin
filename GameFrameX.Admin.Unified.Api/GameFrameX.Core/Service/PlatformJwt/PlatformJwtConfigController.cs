using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.PlatformJwt.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.PlatformJwt;

[PlatformScoped]
public sealed class PlatformJwtConfigController : BaseController
{
    private readonly PlatformJwtConfigService _service;

    public PlatformJwtConfigController(PlatformJwtConfigService service)
    {
        _service = service;
    }

    /// <summary>获取平台 JWT 配置详情。签名密钥只返回掩码，不返回明文。</summary>
    [HttpPost]
    [DisplayName("获取平台JWT配置详情")]
    public Task<PlatformJwtConfigResponse> DetailAsync()
    {
        return _service.DetailAsync();
    }

    /// <summary>保存平台 JWT 配置。每次成功保存都会递增全局令牌版本，使所有旧 AccessToken 和 RefreshToken 立即失效。</summary>
    [HttpPost]
    [DisplayName("更新平台JWT配置")]
    [SqlSugarTransaction]
    public Task UpdateAsync([FromBody] PlatformJwtConfigUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }
}
