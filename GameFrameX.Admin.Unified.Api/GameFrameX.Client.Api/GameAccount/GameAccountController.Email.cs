using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.GameAccount.Dto;
using System.Security.Cryptography;
using GameFrameX.Client.Api.Services.Auth;
using System.Collections.Concurrent;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.GameUserEmail.Dto;
using GameFrameX.Client.Api.Services.Email;
using GameFrameX.Core.Middleware;
using GameFrameX.Foundation.Extensions;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 邮件发送频率限制记录（邮箱 → 最后发送时间）
    /// </summary>
    private static readonly ConcurrentDictionary<string, DateTime> _sendRateLimiter = new();

    /// <summary>
    /// 邮件每日发送计数（邮箱+日期 → 已发送次数）
    /// </summary>
    private static readonly ConcurrentDictionary<string, int> _dailySendCounter = new();

    private const int MinSendIntervalSeconds = 60;
    private const int MaxDailySendCount = 10;

    private const string ChineseRegistrationTemplate = "145225";
    private const string EnglishRegistrationTemplate = "145226";
    private const string ChineseResetTemplate = "145227";
    private const string EnglishResetTemplate = "145228";

    /// <summary>邮箱凭证只写入邮箱绑定。内部用户名和随机口令不构成第二套用户可用密码。</summary>
    [HttpPost]
    public Task<HttpJsonResultData<GetGameUserEntityResponse>> RegisterByEmail([FromBody] RegisterByEmailRequest input)
    {
        return RegisterAccountAsync(new GameUserGuestRegisterEntityRequest
        {
            PackageId = input.PackageId,
            UserName = Guid.NewGuid().ToString("N"),
            Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
        }, input);
    }

    // 历史验证码按实际发送的模板区分用途。只消费最新匹配记录，过期或已使用的记录不能回退。
    private async Task<bool> ConsumeEmailCodeAsync(long applicationId, string email, string code, EmailPurpose? purpose)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code)) { return false; }
        var database = PRepository.Context;
        var verification = await database.Queryable<GameUserEmailEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Email == email && row.UserName == email &&
                row.Code == code && row.IsDeleted == false && row.IsEnabled == true)
            .OrderByDescending(row => row.Id).FirstAsync();
        if (verification == null || verification.ExpirationTime <= TimerHelper.UnixTimeSeconds()) { return false; }
        if (purpose == EmailPurpose.PlayerRegisterCode && verification.TemplateId is not (ChineseRegistrationTemplate or EnglishRegistrationTemplate))
        {
            return false;
        }
        if (purpose == EmailPurpose.PlayerPasswordReset && verification.TemplateId is not (ChineseResetTemplate or EnglishResetTemplate))
        {
            return false;
        }
        verification.ExpirationTime = 0;
        return await database.UpdateWithOptimisticLockAsync(verification) == 1;
    }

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
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        await RequireSelfAsync(gameUserEntity.Id);
        var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        return await GameSessionLogin.CommitAccountAsync(PRepository.Context, async () =>
        {
            if (!await ConsumeEmailCodeAsync(applicationId, input.UserName, input.Code, EmailPurpose.PlayerPasswordReset))
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.EmailCodeNotFoundOrExpired, ErrorLocalizer.Localize(AccountErrorCode.EmailCodeNotFoundOrExpired));
            }
            gameUserEntity.EmailPassword = _gameUserPasswordService.Hash(input.Password);
            await PRepository.Context.UpdateWithOptimisticLockAsync(gameUserEntity);
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        });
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
        return await GameSessionLogin.CommitAccountAsync(PRepository.Context, async () =>
        {
            // 检查用户是否存在
            var entity = await PRepository.GetFirstAsync(u => u.Id == input.UserId);
            if (entity == null)
            {
                return HttpJsonResultData<GetGameUserEntityResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
            }

            // 检查邮箱账号是否已被其他用户绑定
            var conflictingAccount = await PRepository.GetFirstAsync(u => (u.UserName == input.Email || u.Email == input.Email) && u.Id != input.UserId);
            if (conflictingAccount != null)
            {
                return HttpJsonResultData<GetGameUserEntityResponse>.Error((int)AccountErrorCode.AccountEmailByOtherUser, ErrorLocalizer.Localize(AccountErrorCode.AccountEmailByOtherUser));
            }

            // 验证邮箱验证码
            var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
            if (!await ConsumeEmailCodeAsync(applicationId, input.Email, input.Code, EmailPurpose.PlayerRegisterCode))
            {
                return HttpJsonResultData<GetGameUserEntityResponse>.Error((int)AccountErrorCode.EmailCodeNotFoundOrExpired, ErrorLocalizer.Localize(AccountErrorCode.EmailCodeNotFoundOrExpired));
            }

            // 更新用户的邮箱账号信息
            entity.Email = input.Email;
            entity.EmailPassword = _gameUserPasswordService.Hash(input.Password);
            var executeCommandAsync = await PRepository.UpdateColumnsWithOptimisticLockAsync(entity, u => new { u.Email, u.EmailPassword, });

            if (executeCommandAsync > 0)
            {
                var output = entity.Adapt<GetGameUserEntityResponse>();
                output.CreatedTime = entity.CreatedTime;

                output.IsGuest = IsGuest(entity);
                return HttpJsonResultData<GetGameUserEntityResponse>.Success(output);
            }

            return HttpJsonResultData<GetGameUserEntityResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
        }, claimsIdentifier: true);
    }

    /// <summary>
    /// 发送注册邮件验证码
    /// </summary>
    /// <param name="input"></param>
    /// <param name="sender">玩家邮件发送服务。</param>
    /// <returns></returns>
    [HttpPost]
    public Task<HttpJsonResultData<BaseOperationAckResponse>> SendRegister([FromBody] GameAccountEmailCodeRequest input, [FromServices] IEmailSender sender)
    {
        return SendCodeAsync(input, sender, EmailPurpose.PlayerRegisterCode);
    }

    /// <summary>
    /// 验证邮件验证码
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> VerifyCode([FromBody] GameUserMailVerifyEntityRequest input)
    {
        var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext);
        if (!await ConsumeEmailCodeAsync(applicationId, input.Email, input.Code, null))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AccountErrorCode.EmailCodeNotFoundOrExpired, ErrorLocalizer.Localize(AccountErrorCode.EmailCodeNotFoundOrExpired));
        }
        return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
    }

    /// <summary>
    /// 发送重置密码邮件验证码
    /// </summary>
    /// <param name="input"></param>
    /// <param name="sender">玩家邮件发送服务。</param>
    /// <returns></returns>
    [HttpPost]
    public Task<HttpJsonResultData<BaseOperationAckResponse>> SendReset([FromBody] GameAccountEmailCodeRequest input, [FromServices] IEmailSender sender)
    {
        return SendCodeAsync(input, sender, EmailPurpose.PlayerPasswordReset);
    }

    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SendCodeAsync(GameAccountEmailCodeRequest input, IEmailSender sender, EmailPurpose purpose)
    {
        var applicationId = await new ApplicationRuntimeResolver(PRepository.Context).RequireAsync(HttpContext, input.PackageId);
        var rateKey = $"{applicationId}:{input.Email}";
        var rateLimitError = CheckEmailRateLimit(rateKey);
        if (rateLimitError != null)
        {
            return rateLimitError;
        }

        var reset = purpose == EmailPurpose.PlayerPasswordReset;
        if (reset && !await PRepository.IsAnyAsync(user => user.Email == input.Email))
        {
            // 不暴露账号不存在信息，返回成功避免枚举攻击
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        var entity = input.Adapt<GameUserEmailEntity>();
        entity.ApplicationId = applicationId;
        entity.IsEnabled = true;
        entity.IsDeleted = false;
        entity.UserName = input.Email;
        entity.Code = System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        entity.ExpirationTime = TimerHelper.UnixTimeSeconds() + 5 * 60; //设置过期时间为5分钟后

        var chinese = input.Language.Contains("zh");
        entity.TemplateId = reset ? (chinese ? ChineseResetTemplate : EnglishResetTemplate)
            : (chinese ? ChineseRegistrationTemplate : EnglishRegistrationTemplate);

        var templateData = new Dictionary<string, string>
        {
            { "expiry_minutes", "5" }, // 设置过期时间为5分钟
            { "username", input.Email },
            { "verification_code", entity.Code },
        };
        var subject = reset ? (chinese ? "找回密码" : "Password Recovery")
            : (chinese ? "欢迎注册" : "Welcome to Register");
        var result = await sender.SendTemplateAsync(purpose, input.Email, Convert.ToUInt64(entity.TemplateId), subject, templateData);

        if (result)
        {
            await _gameUserEmailService.InsertAsync(entity);
            RecordEmailSent(rateKey);
            return HttpJsonResultData<BaseOperationAckResponse>.Success(new BaseOperationAckResponse());
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
    }

    /// <summary>
    /// 检查邮件发送频率限制（60秒间隔 + 每日10次上限）
    /// </summary>
    private HttpJsonResultData<BaseOperationAckResponse>? CheckEmailRateLimit(string email)
    {
        // 60 秒间隔检查
        if (_sendRateLimiter.TryGetValue(email, out var lastSent))
        {
            var elapsed = (DateTime.UtcNow - lastSent).TotalSeconds;
            if (elapsed < MinSendIntervalSeconds)
            {
                var remaining = (int)(MinSendIntervalSeconds - elapsed);
                return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
            }
        }

        // 每日次数检查
        var dailyKey = $"{email}:{DateTime.UtcNow:yyyyMMdd}";
        if (_dailySendCounter.TryGetValue(dailyKey, out var count) && count >= MaxDailySendCount)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
        }

        return null;
    }

    /// <summary>
    /// 记录邮件发送（更新频率限制计数器）
    /// </summary>
    private static void RecordEmailSent(string email)
    {
        _sendRateLimiter[email] = DateTime.UtcNow;

        var dailyKey = $"{email}:{DateTime.UtcNow:yyyyMMdd}";
        _dailySendCounter.AddOrUpdate(dailyKey, 1, (_, v) => v + 1);
    }

}