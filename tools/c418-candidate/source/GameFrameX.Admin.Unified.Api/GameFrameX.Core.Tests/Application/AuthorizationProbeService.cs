using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Base;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 授权链路探针：未登记为平台级操作的真实 MVC 端点，只用于验证应用授权在宿主管线中的判定，不承载业务。
/// </summary>
[ApiDescriptionSettings(Order = 1)]
public sealed class AuthorizationProbeService : IAdminApiController
{
    /// <summary>
    /// 应用级探针端点（绑定多个动作按钮），进入即返回 true。
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [global::System.ComponentModel.DisplayName("授权探针分页")]
    public Task<bool> PageAsync()
    {
        return Task.FromResult(true);
    }

    /// <summary>
    /// 应用级探针端点，只绑定运营邮件动作，用于区分「缺动作权限」与「缺应用授权」。
    /// </summary>
    [HttpPost("mail")]
    [ApiDescriptionSettings(Name = "Mail")]
    [global::System.ComponentModel.DisplayName("授权探针运营邮件动作")]
    public Task<bool> MailAsync()
    {
        return Task.FromResult(true);
    }

    /// <summary>
    /// 平台级探针端点，按全局角色授权判定，不读取目标应用。
    /// </summary>
    [HttpPost("platform")]
    [PlatformScoped]
    [ApiDescriptionSettings(Name = "Platform")]
    [global::System.ComponentModel.DisplayName("授权探针平台级动作")]
    public Task<bool> PlatformAsync()
    {
        return Task.FromResult(true);
    }

    /// <summary>
    /// 自动绑定探针端点：没有任何显式种子按钮，由目录同步自动挂隐藏按钮，用于显式接替与恢复的对照。
    /// </summary>
    [HttpPost("auto")]
    [ApiDescriptionSettings(Name = "Auto")]
    [global::System.ComponentModel.DisplayName("授权探针自动绑定动作")]
    public Task<bool> AutoAsync()
    {
        return Task.FromResult(true);
    }

    /// <summary>
    /// 匿名公开探针端点，用于确认匿名协议不受已认证主体失效校验影响。
    /// </summary>
    [HttpPost("public")]
    [AllowAnonymous]
    [ApiDescriptionSettings(Name = "Public")]
    [global::System.ComponentModel.DisplayName("授权探针匿名公开动作")]
    public Task<bool> PublicAsync()
    {
        return Task.FromResult(true);
    }
}
