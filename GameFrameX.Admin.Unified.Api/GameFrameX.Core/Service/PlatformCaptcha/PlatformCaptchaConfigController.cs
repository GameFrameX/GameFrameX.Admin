using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.PlatformCaptcha.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.PlatformCaptcha;

[PlatformScoped]
public sealed class PlatformCaptchaConfigController : BaseController
{
    private readonly PlatformCaptchaConfigService _service;

    public PlatformCaptchaConfigController(PlatformCaptchaConfigService service)
    {
        _service = service;
    }

    /// <summary>获取平台图形验证码配置详情。</summary>
    [HttpPost]
    [DisplayName("获取平台图形验证码配置详情")]
    public Task<PlatformCaptchaConfigResponse> DetailAsync()
    {
        return _service.DetailAsync();
    }

    /// <summary>
    /// 保存平台图形验证码配置。每次保存原子递增版本，使旧验证码立即失效。
    /// 采用乐观并发：以读取时的完整 !:SystemConfigEntity.Value 作为比较基准执行条件更新，
    /// 受影响行数为 0 表示期间有并发写入，重读后重算版本并重试，保证版本号在并发下严格单调递增。
    /// </summary>
    [HttpPost]
    [DisplayName("更新平台图形验证码配置")]
    [SqlSugarTransaction]
    public Task UpdateAsync([FromBody] PlatformCaptchaConfigUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }
}
