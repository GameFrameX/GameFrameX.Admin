using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.Services.Email;
using System.ComponentModel.DataAnnotations;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.Filter;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;

namespace GameFrameX.Client.Api.GameAccount;

/// <summary>
/// 游戏账号管理
/// </summary>
[SuppressMonitor]
[RequirePlayerSession]
public partial class GameAccountController : BaseController<GameUserEntity>
{
    private readonly ClientApiTokenIssuer _clientApiTokenIssuer;
    private readonly ClientApiSessionKeyIssuer _clientApiSessionKeyIssuer;
    private readonly SqlSugarRepository<GameUserEmailEntity> _gameUserEmailService;
    private readonly GameUserPasswordService _gameUserPasswordService;

    private PlayerSession CurrentPlayer => HttpContext.Features.Get<PlayerSession>()
                                           ?? throw new BadHttpRequestException("缺少玩家会话", StatusCodes.Status403Forbidden);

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
    /// 在可信应用内注册并登录游客账号。全局身份、目标应用首次档案及会话一起提交。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [RequireApplicationOnly]
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public async Task<HttpJsonResultData<GameAccountDetailResponse>> Register([FromBody] GameAccountGuestRegisterRequest input)
    {
        // 保留历史用户名登录。新注册不得用普通入口抢占邮箱标识。
        if (new EmailAddressAttribute().IsValid(input.UserName))
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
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
            return HttpJsonResultData<GameAccountDetailResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
        }

        ClientRequestTrace.Current?.Step("校验注册分包");
        var application = await PaymentPackageScope.RequireApplicationAsync(PRepository.Context, HttpContext, input.PackageId);
        if (application is not long applicationId)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var database = PRepository.Context;
        ClientRequestTrace.Current?.Step("开始账号注册事务");
        return await GameSessionLogin.CommitAccountAsync(database, async () =>
        {
            ClientRequestTrace.Current?.Step("检查账号占用");
            if (await PRepository.IsAnyAsync(user => user.UserName == identifier || user.Email == identifier ||
                                                     user.UserName == input.UserName || user.Email == input.UserName))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error(AccountErrorCode.AccountExists, ErrorLocalizer.Localize(AccountErrorCode.AccountExists));
            }

            if (emailRegistration != null && !await ConsumeEmailCodeAsync(applicationId, emailRegistration.Email,
                    emailRegistration.Code, EmailPurpose.PlayerRegisterCode))
            {
                return HttpJsonResultData<GameAccountDetailResponse>.Error(AccountErrorCode.EmailCodeNotFoundOrExpired, ErrorLocalizer.Localize(AccountErrorCode.EmailCodeNotFoundOrExpired));
            }

            ClientRequestTrace.Current?.Step("创建账号");
            var entity = await RegisterIdentityAsync(PRepository, input, _gameUserPasswordService, emailRegistration);
            ClientRequestTrace.Current?.Step("建立玩家档案");
            await new ApplicationPlayerProfileService(database).EnsureAsync(applicationId, entity.Id);
            var sessionKeyId = Guid.NewGuid().ToString("N");
            var provider = emailRegistration == null ? "Guest" : "Email";
            ClientRequestTrace.Current?.Step("签发注册令牌");
            var token = await _clientApiTokenIssuer.IssueAsync(entity, provider, applicationId, sessionKeyId, input.PackageId);
            ClientRequestTrace.Current?.Step("签发注册会话密钥");
            var sessionKey = await _clientApiSessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId, input.PackageId);
            var output = CreateAccountOutput(entity);
            output.AccessToken = token.Token;
            output.ExpireTime = token.ExpireTime;
            output.Provider = provider;
            output.SessionKeyId = sessionKey.Kid;
            output.SessionKeySecret = sessionKey.Secret;
            return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
        }, true);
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
        var userId = CurrentPlayer.UserId;
        var entity = await PRepository.GetFirstAsync(u => u.Id == userId);
        if (entity == null)
        {
            return HttpJsonResultData<GameAccountDetailResponse>.Error(AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        var output = CreateAccountOutput(entity);
        return HttpJsonResultData<GameAccountDetailResponse>.Success(output);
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
        if (!await repository.InsertAsync(entity))
        {
            throw new InvalidOperationException("账号创建失败");
        }

        return entity;
    }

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
        var userId = CurrentPlayer.UserId;
        var entity = await PRepository.GetFirstAsync(m => m.Id == userId);
        if (entity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (entity.Status == GameUserStatus.Deleted)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AccountErrorCode.AccountDeleting, ErrorLocalizer.Localize(AccountErrorCode.AccountDeleting));
        }

        if (entity.Status != GameUserStatus.Active)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        entity.Status = GameUserStatus.Deleted;
        entity.DeletedTime = TimerHelper.UnixTimeSeconds() + 7 * 24 * 60 * 60;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Error(SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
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
        var userId = CurrentPlayer.UserId;
        var entity = await PRepository.GetFirstAsync(m => m.Id == userId);
        if (entity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (entity.Status != GameUserStatus.Deleted)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        entity.Status = GameUserStatus.Active;
        entity.DeletedTime = null;
        var result = await PRepository.Context.UpdateWithOptimisticLockAsync(entity) > 0;
        if (result)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Error(SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }
}