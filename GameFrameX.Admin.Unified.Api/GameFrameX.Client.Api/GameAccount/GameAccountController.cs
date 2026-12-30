using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.Services.Email;
using System.ComponentModel.DataAnnotations;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Mvc.Filters;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.Filter;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Base;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;

namespace GameFrameX.Client.Api.GameAccount;

// GameUserEntity 的绑定字段（WeChatId/QqId/Email/EmailPassword/FacebookId/AppleId/GoogleId/TwitterId/DiscordId/DeviceId）声明为非空 string
// （带 = null! 初始化器的 ORM 实体），但底层 DB 列允许 NULL；解绑/清除路径需赋值 null 以写回 NULL（既有 ORM 语义），
// 这些赋值触发 CS8625。集中抑制以避免分散的 #pragma 包裹。
#pragma warning disable CS8625 // 实体绑定字段声明非空但 DB 列允许 NULL，解绑时赋 null 写回 NULL 是 ORM 语义

/// <summary>
/// 游戏账号管理
/// </summary>
[SuppressMonitor]
public partial class GameAccountController : BaseController<GameUserEntity>
{
    private readonly ClientApiTokenIssuer _clientApiTokenIssuer;
    private readonly ClientApiSessionKeyIssuer _clientApiSessionKeyIssuer;
    private readonly SqlSugarRepository<GameUserEmailEntity> _gameUserEmailService;
    private readonly GameUserPasswordService _gameUserPasswordService;


    /// <summary>玩家自助动作声明的玩家标识及可选会话凭据。</summary>
    private sealed record SelfIdentityRequest(long UserId, string? Token);

    public GameAccountController(SqlSugarRepository<GameUserEntity> service, ClientApiTokenIssuer clientApiTokenIssuer,
        ClientApiSessionKeyIssuer clientApiSessionKeyIssuer,
        SqlSugarRepository<GameUserEmailEntity> gameUserEmailService,
        GameUserPasswordService gameUserPasswordService) : base(service)
    {
        _clientApiTokenIssuer = clientApiTokenIssuer;
        _clientApiSessionKeyIssuer = clientApiSessionKeyIssuer;
        _gameUserEmailService = gameUserEmailService;
        _gameUserPasswordService = gameUserPasswordService;
    }

    /// <summary>
    /// 注册和邮箱验证码要求可信应用，其余自助动作还须验证同一应用的本人会话。
    /// </summary>
    /// <param name="context">当前动作执行上下文。</param>
    /// <param name="next">后续动作管道委托。</param>
    /// <returns>异步任务。</returns>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var action = context.ActionDescriptor.RouteValues["action"] ?? string.Empty;
        if (action is nameof(Register) or nameof(RegisterByEmail) or nameof(SendRegister) or nameof(SendReset) or nameof(VerifyCode))
        {
            await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        }
        else
        {
            var input = context.ActionArguments.Values.FirstOrDefault()
                ?? throw new BadHttpRequestException("缺少身份参数", 403);
            var identity = input switch
            {
                GameAccountBindWeChatRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountUnbindWeChatRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindQQRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountUnbindQQRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindFacebookRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountUnbindFacebookRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindGoogleRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountUnbindGoogleRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindAppleRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountUnbindAppleRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindEmailRequest value => new SelfIdentityRequest(value.UserId, null),
                GameAccountBindPhoneRequest value => new SelfIdentityRequest(value.UserId, value.AccessToken),
                GameAccountQueryByIdRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameAccountLogOffRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameAccountUnbindRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameAccountReactivateRequest value => new SelfIdentityRequest(value.Id, null),
                GameAccountResetPasswordRequest value => new SelfIdentityRequest((await PRepository.GetFirstAsync(x => x.Email == value.UserName))?.Id ?? 0, null),
                _ => new SelfIdentityRequest(0L, null),
            };
            if (identity.UserId <= 0) { throw new BadHttpRequestException("身份不可判定", 403); }
            await RequireSelfAsync(identity.UserId, identity.Token);
        }
        await next();
    }

    private async Task RequireSelfAsync(long userId, string? token = null)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            var authorization = Request.Headers.Authorization.ToString();
            token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? authorization[7..] : string.Empty;
        }
        var identity = await _clientApiTokenIssuer.ValidateAsync(token);
        var application = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        if (!identity.IsValid || identity.UserId != userId || identity.ApplicationId != application)
            { throw new BadHttpRequestException("授权无效", 403); }
    }

    #region WeChat

    /// <summary>
    /// 绑定WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindWeChat([FromBody] GameAccountBindWeChatRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.WeChatId == input.WeChatId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountWeChatIdByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountWeChatIdByOtherUser));
        }

        // 更新用户的账号信息
        entity.WeChatId = input.WeChatId;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.WeChatId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    /// <summary>
    /// 解绑WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindWeChatGameUser([FromBody] GameAccountUnbindWeChatRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查用户是否已绑定账号
        if (string.IsNullOrEmpty(entity.WeChatId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindWeChat, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindWeChat));
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountOrPasswordError, ErrorLocalizer.Localize(AccountErrorCode.AccountOrPasswordError));
            }
        }

        // 清除账号信息
        entity.WeChatId = null;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.WeChatId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    #endregion


    #region QQ

    /// <summary>
    /// 绑定QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindQQ([FromBody] GameAccountBindQQRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.QqId == input.QQId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountQQIdByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountQQIdByOtherUser));
        }

        // 更新用户的账号信息
        entity.QqId = input.QQId;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { QQId = u.QqId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }


    /// <summary>
    /// 解绑QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindQQGameUser([FromBody] GameAccountUnbindQQRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查用户是否已绑定账号
        if (string.IsNullOrEmpty(entity.QqId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindQQ, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindQQ));
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountOrPasswordError, ErrorLocalizer.Localize(AccountErrorCode.AccountOrPasswordError));
            }
        }

        // 清除账号信息
        entity.QqId = null;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { QQId = u.QqId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    #endregion


    #region Facebook

    /// <summary>
    /// 绑定Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindFacebook([FromBody] GameAccountBindFacebookRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.FacebookId == input.FacebookId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountFacebookIdByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountFacebookIdByOtherUser));
        }

        // 更新用户的账号信息
        entity.FacebookId = input.FacebookId;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.FacebookId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }


    /// <summary>
    /// 解绑Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindFacebookGameUser([FromBody] GameAccountUnbindFacebookRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查用户是否已绑定Facebook账号
        if (string.IsNullOrEmpty(entity.FacebookId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindFacebook, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindFacebook));
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountOrPasswordError, ErrorLocalizer.Localize(AccountErrorCode.AccountOrPasswordError));
            }
        }

        // 清除Facebook账号信息
        entity.FacebookId = null;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.FacebookId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    #endregion


    /// <summary>
    /// 绑定手机号（D-29：手机号为可解绑绑定项；AccessToken 鉴权，无短信通道故不做验证码校验）
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindPhone([FromBody] GameAccountBindPhoneRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.UserId)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查手机号是否已被其他用户绑定
        var existingUser = await PRepository.GetFirstAsync(u => u.Phone == input.Phone && u.Id != input.UserId);
        if (existingUser != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountPhoneByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountPhoneByOtherUser));
        }

        // 更新用户的手机号
        entity.Phone = input.Phone;
        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { Phone = u.Phone, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    /// <summary>
    /// 在可信应用内注册并登录游客账号。全局身份、目标应用首次档案及会话一起提交。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> Register([FromBody] GameAccountGuestRegisterRequest input)
    {
        // 保留历史用户名登录。新注册不得用普通入口抢占邮箱标识。
        if (new EmailAddressAttribute().IsValid(input.UserName))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
        }
        return await RegisterAccountAsync(input, null);
    }

    private async Task<HttpJsonResultData<GameAccountDetailResponse>> RegisterAccountAsync(
        GameAccountGuestRegisterRequest input, GameAccountRegisterByEmailRequest? emailRegistration)
    {
        var identifier = emailRegistration?.Email ?? input.UserName;
        if (!PasswordLoginProvider.IsValidCredential(identifier, emailRegistration?.Password ?? input.Password) ||
            identifier != identifier.Trim())
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
        }
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var database = PRepository.Context;
        var applicationId = await new ApplicationRuntimeResolver(database).RequireAsync(HttpContext);
        return await GameSessionLogin.CommitAccountAsync(database, async () =>
        {
            if (await PRepository.IsAnyAsync(user => user.UserName == identifier || user.Email == identifier ||
                user.UserName == input.UserName || user.Email == input.UserName))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountExists, ErrorLocalizer.Localize(AccountErrorCode.AccountExists));
            }
            if (emailRegistration != null && !await ConsumeEmailCodeAsync(applicationId, emailRegistration.Email,
                emailRegistration.Code, EmailPurpose.PlayerRegisterCode))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.EmailCodeNotFoundOrExpired, ErrorLocalizer.Localize(AccountErrorCode.EmailCodeNotFoundOrExpired));
            }
            var entity = await RegisterIdentityAsync(PRepository, input, _gameUserPasswordService, emailRegistration);
            await new ApplicationPlayerProfileService(database).EnsureAsync(applicationId, entity.Id);
            var sessionKeyId = Guid.NewGuid().ToString("N");
            var provider = emailRegistration == null ? "Guest" : "Email";
            var token = await _clientApiTokenIssuer.IssueAsync(entity, provider, applicationId, sessionKeyId, input.PackageId);
            var sessionKey = await _clientApiSessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId, input.PackageId);
            var output = CreateAccountOutput(entity);
            output.AccessToken = token.Token;
            output.ExpireTime = token.ExpireTime;
            output.Provider = provider;
            output.SessionKeyId = sessionKey.Kid;
            output.SessionKeySecret = sessionKey.Secret;
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }, claimsIdentifier: true);
    }

    /// <summary>
    /// 获取游戏账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> Get([FromBody] GameAccountQueryByIdRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var entity = await PRepository.GetFirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        var output = CreateAccountOutput(entity);
        return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
    }

    #region Apple

    /// <summary>
    /// 绑定Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindAppleGameUser([FromBody] GameAccountBindAppleRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查谷歌账号是否已被其他用户绑定
        var existingGoogleUser = await PRepository.GetFirstAsync(u => u.AppleId == input.AppleId && u.Id != input.UserId);
        if (existingGoogleUser != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountAppleIdByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountAppleIdByOtherUser));
        }

        // 更新用户的谷歌账号信息
        entity.AppleId = input.AppleId;

        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.AppleId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }


    /// <summary>
    /// 解绑Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindAppleGameUser([FromBody] GameAccountUnbindAppleRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查用户是否已绑定谷歌账号
        if (string.IsNullOrEmpty(entity.GoogleId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindGoogleId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindGoogleId));
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.Password))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountOrPasswordError, ErrorLocalizer.Localize(AccountErrorCode.AccountOrPasswordError));
            }
        }

        // 清除谷歌账号信息
        entity.AppleId = null;

        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.AppleId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    #endregion

    #region Google

    /// <summary>
    /// 绑定谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> BindGoogleGameUser([FromBody] GameAccountBindGoogleRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查谷歌账号是否已被其他用户绑定
        var existingGoogleUser = await PRepository.GetFirstAsync(u => u.GoogleId == input.GoogleId && u.Id != input.UserId);
        if (existingGoogleUser != null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountGoogleIdByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountGoogleIdByOtherUser));
        }

        // 更新用户的谷歌账号信息
        entity.GoogleId = input.GoogleId;

        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.GoogleId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    /// <summary>
    /// 解绑谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindGoogleGameUser([FromBody] GameAccountUnbindGoogleRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        // 检查用户是否已绑定谷歌账号
        if (string.IsNullOrEmpty(entity.GoogleId))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindGoogleId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindGoogleId));
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.Password))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountOrPasswordError, ErrorLocalizer.Localize(AccountErrorCode.AccountOrPasswordError));
            }
        }

        // 清除谷歌账号信息
        entity.GoogleId = null;

        var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.GoogleId, });

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    #endregion

    /// <summary>
    /// 解绑账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> Unbind([FromBody] GameAccountUnbindRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        switch (input.Type)
        {
            case "google":
                // 检查用户是否已绑定谷歌账号
                if (string.IsNullOrEmpty(entity.GoogleId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindGoogleId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindGoogleId));
                }

                // 清除账号信息
                entity.GoogleId = null;
                break;
            case "apple":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.AppleId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindAppleId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindAppleId));
                }

                // 清除账号信息
                entity.AppleId = null;
                break;
            case "facebook":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.FacebookId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindFacebookId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindFacebookId));
                }

                // 清除账号信息
                entity.FacebookId = null;
                break;
            case "twitter":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.TwitterId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindTwitterId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindTwitterId));
                }

                // 清除账号信息
                entity.TwitterId = null;
                break;
            case "discord":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.DiscordId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindDiscordId, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindDiscordId));
                }

                // 清除账号信息
                entity.DiscordId = null;
                break;
            case "wechat":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.WeChatId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindWeChat, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindWeChat));
                }

                // 清除账号信息
                entity.WeChatId = null;
                break;
            case "qq":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.QqId))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindQQ, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindQQ));
                }

                // 清除账号信息
                entity.QqId = null;
                break;
            case "email":
                // 检查用户是否已绑定邮箱账号
                if (string.IsNullOrEmpty(entity.Email))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindEmail, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindEmail));
                }

                // 清除邮箱与邮箱独立密码（D-29：邮箱解绑并入统一 Unbind）
                entity.Email = null;
                entity.EmailPassword = null;
                break;
            case "phone":
                // 检查用户是否已绑定手机号
                if (string.IsNullOrEmpty(entity.Phone))
                {
                    return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountNoBindPhone, ErrorLocalizer.Localize(AccountErrorCode.AccountNoBindPhone));
                }

                // 清除手机号
                entity.Phone = null;
                break;
            default:
                return HttpJsonResultData<GameAccountDetailResponse>.Error((int)AccountErrorCode.AccountUnBindNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountUnBindNotFound));
        }

        // 解绑语义必须写入 null（清空绑定列）；默认 ignoreAllNullColumns=true 会跳过 null 列导致解绑不落库（存量缺陷，D-29 修复）
        var executeCommandAsync = await PRepository.Context.UpdateWithOptimisticLockAsync(entity, ignoreAllNullColumns: false) > 0;

        if (executeCommandAsync)
        {
            var output = entity.Adapt<GameAccountDetailResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }

        return HttpJsonResultData<GameAccountDetailResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    private static bool IsGuest(GameUserEntity entity)
    {
        return
            entity.WeChatId.IsNullOrEmptyOrWhiteSpace() &&
            entity.QqId.IsNullOrEmptyOrWhiteSpace() &&
            entity.Email.IsNullOrEmptyOrWhiteSpace() &&
            entity.AppleId.IsNullOrEmptyOrWhiteSpace() &&
            entity.GoogleId.IsNullOrEmptyOrWhiteSpace() &&
            entity.FacebookId.IsNullOrEmptyOrWhiteSpace() &&
            entity.TwitterId.IsNullOrEmptyOrWhiteSpace() &&
            entity.DiscordId.IsNullOrEmptyOrWhiteSpace();
    }

    private static void EnsureUserStringDefaults(GameUserEntity entity)
    {
        // D-29：绑定字段（邮箱/手机/三方/设备）全部改为可空列，仅必填字段兜底默认值
        entity.Name ??= string.Empty;
        entity.UserName ??= string.Empty;
        entity.Password ??= string.Empty;
    }

    /// <summary>登记共享身份的内部操作，仅保存账号和密码哈希。本身不建立应用关联或签发会话。</summary>
    internal static async Task<GameUserEntity> RegisterIdentityAsync(SqlSugarRepository<GameUserEntity> repository,
        GameAccountGuestRegisterRequest input, GameUserPasswordService passwords, GameAccountRegisterByEmailRequest? verifiedEmail = null)
    {
        var entity = input.Adapt<GameUserEntity>();
        entity.Name = input.UserName;
        entity.Status = GameUserStatus.Active;
        entity.Password = passwords.Hash(input.Password);
        if (verifiedEmail != null)
        {
            entity.Email = verifiedEmail.Email;
            entity.EmailPassword = passwords.Hash(verifiedEmail.Password);
        }
        EnsureUserStringDefaults(entity);
        if (!await repository.InsertAsync(entity)) { throw new InvalidOperationException("账号创建失败"); }
        return entity;
    }

    /// <summary>登录入口的包身份核对：请求体分包必须大于 0 且属于已验签应用。</summary>
    /// <remarks>Login entry package identity check: the package declared in the request body must be greater than zero and belong to the verified-signature application.</remarks>
    private Task<bool> IsLoginPackageValidAsync(long packageId)
        => PaymentPackageScope.IsApplicationPackageAsync(PRepository.Context, HttpContext, packageId);

    private GameAccountDetailResponse CreateAccountOutput(GameUserEntity entity)
    {
        var output = entity.Adapt<GameAccountDetailResponse>();
        output.CreatedTime = entity.CreatedTime;
        output.IsGuest = IsGuest(entity);
        output.Status = entity.Status.ToString();
        return output;
    }

    /// <summary>
    /// 注销账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(BaseOperationAckResponse))]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> LogOff([FromBody] GameAccountLogOffRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var entity = await PRepository.GetFirstAsync(m => m.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountDeleting, ErrorLocalizer.Localize(AccountErrorCode.AccountDeleting));
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        entity.Status = GameUserStatus.Deleted;
        entity.DeletedTime = TimerHelper.UnixTimeSeconds() + 7 * 24 * 60 * 60;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    /// <summary>
    /// 重新激活账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(BaseOperationAckResponse))]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> ReActive([FromBody] GameAccountReactivateRequest input)
    {
        await RequireSelfAsync(input.Id);
        var entity = await PRepository.GetFirstAsync(m => m.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (entity.Status != GameUserStatus.Deleted)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        entity.Status = GameUserStatus.Active;
        entity.DeletedTime = null;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }
}
