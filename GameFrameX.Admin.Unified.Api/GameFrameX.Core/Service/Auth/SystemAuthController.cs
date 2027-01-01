using GameFrameX.Core.Service;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Logging;
using GameFrameX.Core.Service.Auth.Dto;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Auth;

public sealed class SystemAuthController : BaseController
{
    private readonly SystemAuthService _service;

    public SystemAuthController(SystemAuthService service)
    {
        _service = service;
    }

    /// <summary>账号密码登录</summary>
    /// <remarks>首次安装时通过初始化配置或首装向导设置超级管理员密码。</remarks>
    /// <param name="input">登录凭据与验证码。</param>
    [HttpPost]
    [DisplayName("账号密码登录")]
    [AllowAnonymous]
    public Task<LoginResponse> LoginAsync([FromBody] [Required] LoginRequest input)
    {
        return _service.LoginAsync(input);
    }

    /// <summary>获取登录账号</summary>
    [ActionName("userInfo")]
    [HttpGet]
    [DisplayName("获取登录账号")]
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    public Task<LoginUserResponse> GetUserInfoAsync()
    {
        return _service.GetUserInfoAsync();
    }

    /// <summary>获取刷新Token</summary>
    /// <param name="accessToken"></param>
    [ActionName("refreshToken")]
    [HttpGet]
    [DisplayName("获取刷新Token")]
    [AuthenticatedOnly]
    public Task<HttpJsonResultData<RefreshTokenResponse>> GetRefreshTokenAsync([FromQuery] string accessToken)
    {
        return _service.GetRefreshTokenAsync(accessToken);
    }

    /// <summary>退出系统</summary>
    [HttpPost]
    [DisplayName("退出系统")]
    [AuthenticatedOnly]
    public void Logout()
    {
        _service.Logout();
    }

    /// <summary>获取登录配置</summary>
    [ActionName("loginConfig")]
    [HttpGet]
    [DisplayName("获取登录配置")]
    [AllowAnonymous]
    [SuppressMonitor]
    public Task<HttpJsonResultData<LoginConfigResponse>> GetLoginConfigAsync()
    {
        return _service.GetLoginConfigAsync();
    }

    /// <summary>获取水印配置</summary>
    [ActionName("watermarkConfig")]
    [HttpGet]
    [DisplayName("获取水印配置")]
    [AuthenticatedOnly]
    [SuppressMonitor]
    public Task<HttpJsonResultData<WatermarkConfigResponse>> GetWatermarkConfigAsync()
    {
        return _service.GetWatermarkConfigAsync();
    }

    /// <summary>获取验证码</summary>
    [ActionName("captcha")]
    [HttpGet]
    [DisplayName("获取验证码")]
    [AllowAnonymous]
    [SuppressMonitor]
    public Task<HttpJsonResultData<CaptchaResponse>> GetCaptchaAsync()
    {
        return _service.GetCaptchaAsync();
    }

    /// <summary>
    /// 平台超管首装密码初始化：仅在密码未配置窗口内可用，设置成功即自动登录。
    ///
    /// fail-closed：密码一旦配置（向导设置或环境变量注入）该端点永久拒绝；
    /// 条件更新（WHERE password_configured = false）保证并发竞速只有一票生效。
    /// </summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("平台超管首装密码初始化")]
    [AllowAnonymous]
    [SuppressMonitor]
    public Task<LoginResponse> SetupSuperAdminPasswordAsync([FromBody] [Required] SetupSuperAdminPasswordRequest input)
    {
        return _service.SetupSuperAdminPasswordAsync(input);
    }

    /// <summary>Swagger登录检查</summary>
    [HttpPost("/swagger/checkUrl")]
    [DisplayName("Swagger登录检查")]
    [AllowAnonymous]
    [NonUnify]
    public int SwaggerCheckUrl()
    {
        return _service.SwaggerCheckUrl();
    }

    /// <summary>Swagger登录提交</summary>
    [HttpPost("/swagger/submitUrl")]
    [DisplayName("Swagger登录提交")]
    [AllowAnonymous]
    [NonUnify]
    public Task<int> SwaggerSubmitUrlAsync([FromForm] SwaggerAuthRequest auth)
    {
        return _service.SwaggerSubmitUrlAsync(auth);
    }
}
