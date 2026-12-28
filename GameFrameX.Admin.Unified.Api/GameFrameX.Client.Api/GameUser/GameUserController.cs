using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Mvc.Filters;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.Filter;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Base;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;

namespace GameFrameX.Client.Api.GameUser;

// GameUserEntity 的绑定字段（WeChatId/QqId/Email/EmailPassword/FacebookId/AppleId/GoogleId/TwitterId/DiscordId/DeviceId）声明为非空 string
// （带 = null! 初始化器的 ORM 实体），但底层 DB 列允许 NULL；解绑/清除路径需赋值 null 以写回 NULL（既有 ORM 语义），
// 这些赋值触发 CS8625。集中抑制以避免 12 处分散的 #pragma 包裹。
#pragma warning disable CS8625 // 实体绑定字段声明非空但 DB 列允许 NULL，解绑时赋 null 写回 NULL 是 ORM 语义

/// <summary>
/// 程序版本控制器
/// </summary>
public class GameUserController : BaseController<GameUserEntity>
{
    private readonly ClientApiTokenIssuer _clientApiTokenIssuer;
    private readonly ClientApiSessionKeyIssuer _clientApiSessionKeyIssuer;
    private readonly Repository<GameUserEmailEntity> _gameUserEmailService;
    private readonly GameUserPasswordService _gameUserPasswordService;


    /// <summary>玩家自助动作声明的玩家标识及可选会话凭据。</summary>
    private sealed record SelfIdentityRequest(long UserId, string? Token);
    /*private readonly GoogleOAuth2Service _googleOAuth2Service;*/

    /// <summary>
    ///
    /// </summary>
    /// <param name="service"></param>
    /// <param name="clientApiTokenIssuer"></param>
    /// <param name="clientApiSessionKeyIssuer">登录期 per-session 会话密钥签发服务</param>
    /// <param name="gameUserEmailService"></param>
    /// <param name="gameUserPasswordService">玩家账号密码哈希服务（PBKDF2， /）</param>
    /*/// <param name="googleOAuth2Service"></param>*/
    public GameUserController(SqlSugarRepository<GameUserEntity> service, ClientApiTokenIssuer clientApiTokenIssuer,
        ClientApiSessionKeyIssuer clientApiSessionKeyIssuer,
        Repository<GameUserEmailEntity> gameUserEmailService,
        GameUserPasswordService gameUserPasswordService
        /*, GoogleOAuth2Service googleOAuth2Service*/
    ) : base(service)
    {
        _clientApiTokenIssuer = clientApiTokenIssuer;
        _clientApiSessionKeyIssuer = clientApiSessionKeyIssuer;
        _gameUserEmailService = gameUserEmailService;
        _gameUserPasswordService = gameUserPasswordService;

        /*_googleOAuth2Service = googleOAuth2Service;*/
    }
    /// <summary>
    /// 在控制器动作执行前完成应用上下文与玩家本人身份守卫：登录先证明应用，身份自助先证明本人，均在任何数据库改写之前执行。
    /// </summary>
    /// <param name="context">当前动作执行上下文。</param>
    /// <param name="next">后续动作管道委托。</param>
    /// <returns>异步任务。</returns>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var action = context.ActionDescriptor.RouteValues["action"] ?? string.Empty;
        if (action is "Register" or "Login" or "EmailLogin" or "DeviceLogin" or "WeChatLogin" or "QQLogin"
            or "FacebookLogin" or "GoogleLogin" or "AppleLogin")
        {
            await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
            var loginInput = context.ActionArguments.Values.FirstOrDefault();
            if (loginInput is LoginDeviceRequest or LoginWeChatRequest or LoginQQRequest or LoginFacebookRequest or LoginGoogleRequest or AppleLoginRequest)
            {
                // 旧协议只有公开的外部标识，不能把它当作玩家凭证；已登录身份只可重登自己的绑定。
                var user = loginInput switch
                {
                    LoginDeviceRequest value when !string.IsNullOrWhiteSpace(value.DeviceId) => await PRepository.GetFirstAsync(x => x.DeviceId == value.DeviceId),
                    LoginWeChatRequest value when !string.IsNullOrWhiteSpace(value.WeChatId) => await PRepository.GetFirstAsync(x => x.WeChatId == value.WeChatId),
                    LoginQQRequest value when !string.IsNullOrWhiteSpace(value.QQId) => await PRepository.GetFirstAsync(x => x.QqId == value.QQId),
                    LoginFacebookRequest value when !string.IsNullOrWhiteSpace(value.FacebookId) => await PRepository.GetFirstAsync(x => x.FacebookId == value.FacebookId),
                    LoginGoogleRequest value when !string.IsNullOrWhiteSpace(value.GoogleId) => await PRepository.GetFirstAsync(x => x.GoogleId == value.GoogleId),
                    AppleLoginRequest value when !string.IsNullOrWhiteSpace(value.AppleId) => await PRepository.GetFirstAsync(x => x.AppleId == value.AppleId),
                    _ => null,
                };
                if (user != null) { await RequireSelfAsync(user.Id); }
                else
                    { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }
            }
        }
        else
        {
            var input = context.ActionArguments.Values.FirstOrDefault()
                ?? throw new BadHttpRequestException("缺少身份参数", 403);
            var identity = input switch
            {
                BindWeChatGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                UnbindWeChatGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindQQGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                UnbindQQGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindFacebookGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                UnbindFacebookGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindGoogleGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                UnbindGoogleGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindAppleGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                UnbindAppleGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindEmailGameUserRequest value => new SelfIdentityRequest(value.UserId, null),
                BindPhoneGameUserRequest value => new SelfIdentityRequest(value.UserId, value.AccessToken),
                QueryByIdGameUserEntityRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameUserLogOffRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameUserUnbindRequest value => new SelfIdentityRequest(value.Id, value.AccessToken),
                GameUserReActiveRequest value => new SelfIdentityRequest(value.Id, null),
                GameUserResetEntityRequest value => new SelfIdentityRequest((await PRepository.GetFirstAsync(x => x.Email == value.UserName))?.Id ?? 0, null),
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
        if (!identity.IsValid || identity.UserId != userId)
            { throw new BadHttpRequestException("授权无效", 403); }
    }

    #region WeChat

    /// <summary>
    /// WeChat账号重登需要有效的同应用源会话和已绑定的玩家标识
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> WeChatLogin([FromBody] LoginWeChatRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.WeChatId == input.WeChatId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "WeChat", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }


    /// <summary>
    /// 绑定WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindWeChat([FromBody] BindWeChatGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.WeChatId == input.WeChatId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountWeChatIdByOtherUser, "该WeChat账号已被其他用户绑定");
        }

        // 更新用户的账号信息
        entity.WeChatId = input.WeChatId;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.WeChatId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    /// <summary>
    /// 解绑WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UnbindWeChatGameUser([FromBody] UnbindWeChatGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查用户是否已绑定账号
        if (string.IsNullOrEmpty(entity.WeChatId))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindWeChat, "用户未绑定WeChat账号");
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "密码错误");
            }
        }

        // 清除账号信息
        entity.WeChatId = null;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.WeChatId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion


    #region QQ

    /// <summary>
    /// QQ账号重登需要有效的同应用源会话和已绑定的玩家标识
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> QQLogin([FromBody] LoginQQRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.QqId == input.QQId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "QQ", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }


    /// <summary>
    /// 绑定QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindQQ([FromBody] BindQQGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.QqId == input.QQId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountQQIdByOtherUser, "该WeChat账号已被其他用户绑定");
        }

        // 更新用户的账号信息
        entity.QqId = input.QQId;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { QQId = u.QqId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }


    /// <summary>
    /// 解绑QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UnbindQQGameUser([FromBody] UnbindQQGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查用户是否已绑定账号
        if (string.IsNullOrEmpty(entity.QqId))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindQQ, "用户未绑定QQ账号");
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "密码错误");
            }
        }

        // 清除账号信息
        entity.QqId = null;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { QQId = u.QqId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion


    #region Facebook

    /// <summary>
    /// Facebook账号重登需要有效的同应用源会话和已绑定的玩家标识
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> FacebookLogin([FromBody] LoginFacebookRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.FacebookId == input.FacebookId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "Facebook", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }


    /// <summary>
    /// 绑定Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindFacebook([FromBody] BindFacebookGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查账号是否已被其他用户绑定
        var gameUserEntity = await PRepository.GetFirstAsync(u => u.FacebookId == input.FacebookId && u.Id != input.UserId);
        if (gameUserEntity != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountFacebookIdByOtherUser, "该FaceBook账号已被其他用户绑定");
        }

        // 更新用户的账号信息
        entity.FacebookId = input.FacebookId;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.FacebookId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }


    /// <summary>
    /// 解绑Facebook账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UnbindFacebookGameUser([FromBody] UnbindFacebookGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查用户是否已绑定Facebook账号
        if (string.IsNullOrEmpty(entity.FacebookId))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindFacebook, "用户未绑定FaceBook账号");
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
            {
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "密码错误");
            }
        }

        // 清除Facebook账号信息
        entity.FacebookId = null;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.FacebookId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion


    /// <summary>
    /// 重置游戏邮箱账号密码
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(BaseOperationAckResponse))]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> EmailReset([FromBody] GameUserResetEntityRequest input)
    {
        var gameUserEntity = await PRepository.GetFirstAsync(m => m.Email == input.UserName);
        if (gameUserEntity == null)
        {
            // 如果账号不存在，则直接返回错误
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountNotFound, "账号不存在");
        }

        await RequireSelfAsync(gameUserEntity.Id);
        var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        var gameUserEmailEntity = await _gameUserEmailService.GetFirstAsync(u => u.ApplicationId == applicationId && u.Email == input.UserName && u.Code == input.Code && u.ExpirationTime > TimerHelper.UnixTimeSeconds());

        if (gameUserEmailEntity == null)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.EmailCodeNotFoundOrExpired, "验证码错误或已过期，请重新获取验证码。");
        }

        gameUserEntity.EmailPassword = _gameUserPasswordService.Hash(input.Password);
        var updateRows = await PRepository.Context.UpdateWithOptimisticLockAsync(gameUserEntity);
        if (updateRows > 0)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        return HttpJsonResultData<BaseOperationAckResponse>.ServerError();
    }

    #region Email

    /// <summary>
    /// 登录游戏账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> EmailLogin([FromBody] LoginGameUserEntityRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.Email == input.UserName);
        if (entity == null)
        {
            // 账号不存在：执行一次假 Verify 抵御账号枚举（耗时与密码错误路径一致），统一返回账号或密码错误，不泄露账号是否存在
            _gameUserPasswordService.Verify(input.Password, GameUserPasswordService.EnumerationDecoyHash);
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordByEmailError, "账号或密码错误");
        }

        if (!_gameUserPasswordService.Verify(input.Password, entity.EmailPassword ?? string.Empty))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordByEmailError, "账号或密码错误");
        }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "Email", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }


    /// <summary>
    /// 绑定Email账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindEmail([FromBody] BindEmailGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查邮箱账号是否已被其他用户绑定
        var existingGoogleUser = await PRepository.GetFirstAsync(u => u.Email == input.Email && u.Id != input.UserId);
        if (existingGoogleUser != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountEmailByOtherUser, "该邮箱账号已被其他用户绑定");
        }

        // 验证邮箱验证码
        var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        var gameUserEmailEntity = await _gameUserEmailService.GetFirstAsync(u => u.ApplicationId == applicationId && u.Email == input.Email && u.Code == input.Code && u.ExpirationTime > TimerHelper.UnixTimeSeconds());
        if (gameUserEmailEntity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.EmailCodeNotFoundOrExpired, "验证码错误或已过期，请重新获取验证码。");
        }

        // 更新用户的邮箱账号信息
        entity.Email = input.Email;
        entity.EmailPassword = _gameUserPasswordService.Hash(input.Password);
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.Email, u.EmailPassword, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    /// <summary>
    /// 绑定手机号（D-29：手机号为可解绑绑定项；AccessToken 鉴权，无短信通道故不做验证码校验）
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindPhone([FromBody] BindPhoneGameUserRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.UserId)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }

        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查手机号是否已被其他用户绑定
        var existingUser = await PRepository.GetFirstAsync(u => u.Phone == input.Phone && u.Id != input.UserId);
        if (existingUser != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountPhoneByOtherUser, "该手机号已被其他用户绑定");
        }

        // 更新用户的手机号
        entity.Phone = input.Phone;
        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { Phone = u.Phone, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion

    /// <summary>
    /// 在可信应用内注册并登录游客账号。全局身份、目标应用首次档案及会话一起提交。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> Register([FromBody] GameUserGuestRegisterEntityRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var isAny = await PRepository.IsAnyAsync(m => m.UserName == input.UserName);
        if (isAny)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountExists, "账号已存在");
        }

        var output = await CreateLoginOutputAsync(() => RegisterIdentityAsync(PRepository, input, _gameUserPasswordService), "Guest", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }

    /// <summary>
    /// 登录游戏游客账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> Login([FromBody] LoginGameUserEntityRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.UserName == input.UserName);
        if (entity == null)
        {
            // 账号不存在：执行一次假 Verify 抵御账号枚举（耗时与密码错误路径一致），统一返回账号或密码错误，不泄露账号是否存在
            _gameUserPasswordService.Verify(input.Password, GameUserPasswordService.EnumerationDecoyHash);
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "账号或密码错误");
        }

        if (!_gameUserPasswordService.Verify(input.Password, entity.Password))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "账号或密码错误");
        }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "Guest", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }

    /// <summary>
    /// 使用有效本人会话重登既有设备绑定；设备标识不能作为身份凭证，也不能用于匿名建号。
    /// VendorId/InstallId/Channel/Platform/ClientVersion 为记录性字段，当前不落库。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> DeviceLogin([FromBody] LoginDeviceRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        if (string.IsNullOrWhiteSpace(input.DeviceId))
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }
        var entity = await PRepository.GetFirstAsync(m => m.DeviceId == input.DeviceId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }
        await RequireSelfAsync(entity.Id);

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var deviceLoginOutput = await CreateLoginOutputAsync(entity, "Device", input.PackageId);
        deviceLoginOutput.IsNewRegister = false;
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(deviceLoginOutput);
    }

    /*/// <summary>
    /// 更新游戏账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UpdateAsync([FromBody] UpdateGameUserEntityRequest input)
    {
        var entity = input.Adapt<GameUserEntity>();
        var res = await PRepository.AsUpdateable(entity).IgnoreColumns(ignoreAllNullColumns: true).ExecuteCommandAsync();
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(JsonHelper.Serialize(entity));
    }*/

    /// <summary>
    /// 获取游戏账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> Get([FromBody] QueryByIdGameUserEntityRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }

        var entity = await PRepository.GetFirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "账号不存在");
        }

        var output = CreateAccountOutput(entity);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }

    #region Apple

    /// <summary>
    /// 绑定Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindAppleGameUser([FromBody] BindAppleGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查谷歌账号是否已被其他用户绑定
        var existingGoogleUser = await PRepository.GetFirstAsync(u => u.AppleId == input.AppleId && u.Id != input.UserId);
        if (existingGoogleUser != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountAppleIdByOtherUser, "该Apple账号已被其他用户绑定");
        }

        // 更新用户的谷歌账号信息
        entity.AppleId = input.AppleId;

        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.AppleId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }


    /// <summary>
    /// Apple账号重登需要有效的同应用源会话和已绑定的玩家标识
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> AppleLogin([FromBody] AppleLoginRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.AppleId == input.AppleId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "Apple", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }

    /// <summary>
    /// 解绑Apple账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UnbindAppleGameUser([FromBody] UnbindAppleGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查用户是否已绑定谷歌账号
        if (string.IsNullOrEmpty(entity.GoogleId))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindGoogleId, "用户未绑定Apple账号");
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.Password))
            {
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "密码错误");
            }
        }

        // 清除谷歌账号信息
        entity.AppleId = null;

        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.AppleId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion

    #region Google

    /// <summary>
    /// 绑定谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> BindGoogleGameUser([FromBody] BindGoogleGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查谷歌账号是否已被其他用户绑定
        var existingGoogleUser = await PRepository.GetFirstAsync(u => u.GoogleId == input.GoogleId && u.Id != input.UserId);
        if (existingGoogleUser != null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountGoogleIdByOtherUser, "该谷歌账号已被其他用户绑定");
        }

        // 更新用户的谷歌账号信息
        entity.GoogleId = input.GoogleId;

        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.GoogleId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    /// <summary>
    /// 谷歌账号重登需要有效的同应用源会话和已绑定的玩家标识
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> GoogleLogin([FromBody] LoginGoogleRequest input)
    {
        if (!await IsLoginPackageValidAsync(input.PackageId))
        {
            return PackageIdentityError();
        }

        var entity = await PRepository.GetFirstAsync(m => m.GoogleId == input.GoogleId);
        if (entity == null)
            { throw new BadHttpRequestException("外部身份尚无可验证的登录凭证", 403); }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        var output = await CreateLoginOutputAsync(entity, "Google", input.PackageId);
        return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
    }

    /// <summary>
    /// 解绑谷歌账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> UnbindGoogleGameUser([FromBody] UnbindGoogleGameUserRequest input)
    {
        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        // 检查用户是否已绑定谷歌账号
        if (string.IsNullOrEmpty(entity.GoogleId))
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindGoogleId, "用户未绑定谷歌账号");
        }

        // 如果提供了密码，验证密码是否正确（可选的安全验证）
        if (!string.IsNullOrEmpty(input.Password))
        {
            if (!_gameUserPasswordService.Verify(input.Password, entity.Password))
            {
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountOrPasswordError, "密码错误");
            }
        }

        // 清除谷歌账号信息
        entity.GoogleId = null;

        var executeCommandAsync = await PRepository.AsUpdateable(entity).UpdateColumns(u => new { u.GoogleId, }).ExecuteCommandWithOptLockAsync(true);

        if (executeCommandAsync > 0)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
    }

    #endregion

    /// <summary>
    /// 解绑账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GetGameUserEntityResponse))]
    public async Task<HttpJsonResultData<GetGameUserEntityResponse>> Unbind([FromBody] GameUserUnbindRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }

        // 检查用户是否存在
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNotFound, "用户不存在");
        }

        switch (input.Type)
        {
            case "google":
                // 检查用户是否已绑定谷歌账号
                if (string.IsNullOrEmpty(entity.GoogleId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindGoogleId, "用户未绑定谷歌账号");
                }

                // 清除账号信息
                entity.GoogleId = null;
                break;
            case "apple":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.AppleId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindAppleId, "用户未绑定Apple账号");
                }

                // 清除账号信息
                entity.AppleId = null;
                break;
            case "facebook":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.FacebookId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindFacebookId, "用户未绑定Facebook账号");
                }

                // 清除账号信息
                entity.FacebookId = null;
                break;
            case "twitter":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.TwitterId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindTwitterId, "用户未绑定Twitter账号");
                }

                // 清除账号信息
                entity.TwitterId = null;
                break;
            case "discord":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.DiscordId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindDiscordId, "用户未绑定Discord账号");
                }

                // 清除账号信息
                entity.DiscordId = null;
                break;
            case "wechat":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.WeChatId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindWeChat, "用户未绑定WeChat账号");
                }

                // 清除账号信息
                entity.WeChatId = null;
                break;
            case "qq":
                // 检查用户是否已绑定账号
                if (string.IsNullOrEmpty(entity.QqId))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindQQ, "用户未绑定QQ账号");
                }

                // 清除账号信息
                entity.QqId = null;
                break;
            case "email":
                // 检查用户是否已绑定邮箱账号
                if (string.IsNullOrEmpty(entity.Email))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindEmail, "用户未绑定邮箱账号");
                }

                // 清除邮箱与邮箱独立密码（D-29：邮箱解绑并入统一 Unbind）
                entity.Email = null;
                entity.EmailPassword = null;
                break;
            case "phone":
                // 检查用户是否已绑定手机号
                if (string.IsNullOrEmpty(entity.Phone))
                {
                    return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountNoBindPhone, "用户未绑定手机号");
                }

                // 清除手机号
                entity.Phone = null;
                break;
            default:
                return GameApiResult.Error<GetGameUserEntityResponse>(AccountErrorCode.AccountUnBindNotFound, "解绑类型不存在");
        }

        // 解绑语义必须写入 null（清空绑定列）；默认 ignoreAllNullColumns=true 会跳过 null 列导致解绑不落库（存量缺陷，D-29 修复）
        var executeCommandAsync = await PRepository.Context.UpdateWithOptimisticLockAsync(entity, ignoreAllNullColumns: false) > 0;

        if (executeCommandAsync)
        {
            var output = entity.Adapt<GetGameUserEntityResponse>();
            output.CreatedTime = entity.CreatedTime;

            output.IsGuest = IsGuest(entity);
            return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
        }

        return HttpJsonResultData<GetGameUserEntityResponse>.ServerError();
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
        GameUserGuestRegisterEntityRequest input, GameUserPasswordService passwords)
    {
        var entity = input.Adapt<GameUserEntity>();
        entity.Name = input.UserName;
        entity.Status = GameUserStatus.Active;
        entity.Password = passwords.Hash(input.Password);
        EnsureUserStringDefaults(entity);
        if (!await repository.InsertAsync(entity)) { throw new InvalidOperationException("账号创建失败"); }
        return entity;
    }

    private Task<GetGameUserEntityResponse> CreateLoginOutputAsync(GameUserEntity entity, string provider, long packageId)
        => CreateLoginOutputAsync(() => Task.FromResult(entity), provider, packageId);

    /// <summary>登录入口的包身份核对：请求体分包必须大于 0 且属于已验签应用。</summary>
    /// <remarks>Login entry package identity check: the package declared in the request body must be greater than zero and belong to the verified-signature application.</remarks>
    private Task<bool> IsLoginPackageValidAsync(long packageId)
        => PaymentPackageScope.IsApplicationPackageAsync(PRepository.Context, HttpContext, packageId);

    /// <summary>包身份不成立时的统一拒绝信封（请求体分包缺失、不可信或与应用不一致）。</summary>
    private static HttpJsonResultData<GetGameUserEntityResponse> PackageIdentityError()
        => GameApiResult.Error<GetGameUserEntityResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);

    /// <summary>原子提交首次账号、应用档案和会话密钥；签发失败不占用注册身份。同一账号并发首次建档由档案唯一索引仲裁，冲突时回滚重试。</summary>
    private async Task<GetGameUserEntityResponse> CreateLoginOutputAsync(Func<Task<GameUserEntity>> getIdentity, string provider, long packageId)
    {
        var database = PRepository.Context;
        var applicationId = await new ApplicationRuntimeResolver(database).RequireAsync(HttpContext);
        // 并发首次建档的档案唯一冲突会使 PostgreSQL 中止整个事务，回滚后重试即可读到并发方已提交的档案。
        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            using var scope = ParentSnapshots.BeginScope();
            await database.Ado.BeginTranAsync();
            try
            {
                var entity = await getIdentity();
                var sessionKeyId = Guid.NewGuid().ToString("N");
                if (provider is "Device" or "WeChat" or "QQ" or "Facebook" or "Google" or "Apple")
                    { await RequireActiveSourceSessionAsync(entity.Id, applicationId); }
                await new ApplicationPlayerProfileService(database).EnsureAsync(applicationId, entity.Id);
                var token = await _clientApiTokenIssuer.IssueAsync(entity, provider, applicationId, sessionKeyId);
                // 会话绑定登录分包：之后的支付与准支付请求必须携带同一分包。
                var sessionKey = await _clientApiSessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId, packageId);
                var output = CreateAccountOutput(entity);
                output.AccessToken = token.Token;
                output.ExpireTime = token.ExpireTime;
                output.Provider = provider;
                output.SessionKeyId = sessionKey.Kid;
                output.SessionKeySecret = sessionKey.Secret;
                await ParentSnapshots.ConfirmPendingAsync(database);
                await database.Ado.CommitTranAsync();
                return output;
            }
            catch
            {
                await database.Ado.RollbackTranAsync();
                throw;
            }
        }, failure => OptimisticRetry.IsVersionConflict(failure) || IsConcurrentProfileCreation(failure));
    }

    /// <summary>并发首次建档的判定：档案唯一冲突，或该冲突在 PostgreSQL 事务内遗留的中止状态。</summary>
    private static bool IsConcurrentProfileCreation(Exception exception)
        => GamePlayerOrder.Services.PurchaseOrderService.IsUniqueViolation(exception)
           || exception.GetBaseException() is Npgsql.PostgresException { SqlState: "25P02" };

    /// <summary>公开标识重登须持有同一玩家、同一签发应用且仍有效的源会话；密码登录可独立在目标应用认证。源会话快照登记到登录事务，提交前以版本条件确认未被并发禁用或删除。</summary>
    private async Task RequireActiveSourceSessionAsync(long userId, long applicationId)
    {
        var authorization = Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? authorization[7..].Trim() : string.Empty;
        var identity = await _clientApiTokenIssuer.ValidateAsync(token);
        if (!identity.IsValid || identity.UserId != userId || identity.ApplicationId != applicationId || string.IsNullOrEmpty(identity.SessionKeyId))
            { throw new BadHttpRequestException("重登会话无效", 403); }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var source = await PRepository.Context.Queryable<SessionKeyEntity>().Where(row => row.ApplicationId == applicationId
            && row.Kid == identity.SessionKeyId && row.IsEnabled == true && row.IsDeleted == false
            && (row.NotBeforeTime == null || row.NotBeforeTime <= now) && (row.ExpireTime == null || row.ExpireTime > now)).FirstAsync();
        if (source == null) { throw new BadHttpRequestException("重登会话已失效", 403); }
        ParentSnapshots.Track(source);
    }

    private GetGameUserEntityResponse CreateAccountOutput(GameUserEntity entity)
    {
        var output = entity.Adapt<GetGameUserEntityResponse>();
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
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> LogOff([FromBody] GameUserLogOffRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || tokenValidation.UserId != input.Id)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }

        var entity = await PRepository.GetFirstAsync(m => m.Id == input.Id);
        if (entity == null)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountNotFound, "账号不存在");
        }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }

        entity.Status = GameUserStatus.Deleted;
        entity.DeletedTime = TimerHelper.UnixTimeSeconds() + 7 * 24 * 60 * 60;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        return HttpJsonResultData<BaseOperationAckResponse>.ServerError();
    }

    /// <summary>
    /// 重新激活账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(BaseOperationAckResponse))]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> ReActive([FromBody] GameUserReActiveRequest input)
    {
        await RequireSelfAsync(input.Id);
        var entity = await PRepository.GetFirstAsync(m => m.Id == input.Id);
        if (entity == null)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountNotFound, "账号不存在");
        }

        if (entity.Status != GameUserStatus.Deleted)
        {
            return GameApiResult.Error<BaseOperationAckResponse>(AccountErrorCode.AccountDisabled, "账号不是禁用状态");
        }

        entity.Status = GameUserStatus.Active;
        entity.DeletedTime = null;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        return HttpJsonResultData<BaseOperationAckResponse>.ServerError();
    }
}
