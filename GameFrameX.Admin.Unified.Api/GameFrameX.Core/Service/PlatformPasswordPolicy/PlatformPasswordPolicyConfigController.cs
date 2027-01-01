using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.PlatformPasswordPolicy.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.PlatformPasswordPolicy;

[PlatformScoped]
public sealed class PlatformPasswordPolicyConfigController : BaseController
{
    private readonly PlatformPasswordPolicyConfigService _service;

    public PlatformPasswordPolicyConfigController(PlatformPasswordPolicyConfigService service)
    {
        _service = service;
    }

    /// <summary>
    /// 获取平台密码策略配置详情。仅返回 strongPassword/passwordStrengthValidation/passwordStrengthValidationMsg，
    /// 不包含任何 Cryptogram 密钥。
    /// </summary>
    [HttpPost]
    [DisplayName("获取平台密码策略配置详情")]
    public Task<PlatformPasswordPolicyConfigResponse> DetailAsync()
    {
        return _service.DetailAsync();
    }

    /// <summary>
    /// 保存平台密码策略配置。CAS 乐观锁冲突重试；成功后刷新同 Host 快照并镜像同步 CryptogramUtility 密码策略静态属性，
    /// 后续 UserService.ChangePwdAsync 立即按新规则校验。
    /// </summary>
    [HttpPost]
    [DisplayName("更新平台密码策略配置")]
    [SqlSugarTransaction]
    public Task UpdateAsync([FromBody] PlatformPasswordPolicyConfigUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }
}
