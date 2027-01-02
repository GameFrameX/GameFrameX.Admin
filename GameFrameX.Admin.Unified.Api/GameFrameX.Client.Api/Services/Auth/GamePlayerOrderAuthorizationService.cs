using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Core.Localization.Errors;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>
/// 微信小游戏虚拟支付接入：登录（code2Session）与会话签发。
/// 登录按微信官方文档实现；没有配置凭据或会话时按不可用处理，不伪造任何渠道事实。
/// </summary>
public sealed class GamePlayerOrderAuthorizationService
{
    private readonly SqlSugarRepository<GameUserEntity> _users;
    private readonly IWeChatMiniGameIdentityClient _identityClient;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;
    private readonly ClientApiTokenIssuer _tokenIssuer;
    private readonly ClientApiSessionKeyIssuer _sessionKeyIssuer;
    private readonly ILogger<GamePlayerOrderAuthorizationService>? _logger;

    /// <summary>
    /// 创建支付身份授权服务。
    /// </summary>
    /// <param name="users">玩家账号仓储 / Player account repository</param>
    /// <param name="identityClient">微信身份服务 / WeChat identity client</param>
    /// <param name="optionsProvider">虚拟支付配置读取 / Virtual payment options provider</param>
    /// <param name="sessionStore">会话存储 / Session store</param>
    /// <param name="tokenIssuer">访问令牌签发 / Access token issuer</param>
    /// <param name="sessionKeyIssuer">会话密钥签发 / Session key issuer</param>
    /// <param name="logger">账号绑定审计日志。</param>
    public GamePlayerOrderAuthorizationService(SqlSugarRepository<GameUserEntity> users, IWeChatMiniGameIdentityClient identityClient,
        IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, ClientApiTokenIssuer tokenIssuer,
        ClientApiSessionKeyIssuer sessionKeyIssuer, ILogger<GamePlayerOrderAuthorizationService>? logger = null)
    {
        _logger = logger;
        _users = users;
        _identityClient = identityClient;
        _optionsProvider = optionsProvider;
        _sessionStore = sessionStore;
        _tokenIssuer = tokenIssuer;
        _sessionKeyIssuer = sessionKeyIssuer;
    }

    /// <summary>消费统一微信凭证验证结果，校验账号绑定并签发订单专用票据。</summary>
    public async Task<HttpJsonResultData<GamePlayerOrderAuthorizeResponse>> AuthorizeAsync(HttpContext context, long packageId, GamePlayerOrderAuthorizeRequest request)
    {
        long applicationId;

        void RecordRejection(string reason)
        {
            if (request.BindVerifiedAccount)
            {
                _logger?.LogWarning("微信绑定拒写，包 {PackageId}，原因 {Reason}", packageId, reason);
            }
        }

        if (packageId <= 0)
        {
            RecordRejection("缺少有效分包");
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        try
        {
            ClientRequestTrace.Current?.Step("解析订单应用");
            applicationId = await new ApplicationRuntimeResolver(_users.AsSugarClient())
                .RequireAsync(context, packageId, null);
        }
        catch (BadHttpRequestException exception)
        {
            RecordRejection(exception.StatusCode == StatusCodes.Status403Forbidden ? "应用归属不可判定" : "分包归属不可判定");
            // 缺少可信应用上下文按归属不可判定；分包不可信按包身份不成立。
            if (exception.StatusCode == StatusCodes.Status403Forbidden)
            {
                return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(GamePlayerOrderErrorCode.ScopeMismatch, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.ScopeMismatch));
            }

            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        ClientRequestTrace.Current?.Step("查询订单微信配置");
        var options = _optionsProvider.FindForPackage(applicationId, packageId);
        if (options == null || options.RequirePurchaseEnvelope || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Core.Service.Business.SecretCrypto.KeyEnvironmentVariable)))
        {
            RecordRejection("微信配置缺失或无法唯一确定");
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(GamePlayerOrderErrorCode.NotConfigured, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.NotConfigured));
        }

        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 256)
        {
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var provider = new WeChatMiniGameLoginProvider(_optionsProvider, _identityClient, _sessionStore);
        var identity = await provider.VerifyCodeAsync(applicationId, packageId, request.Code, context.RequestAborted);
        if (identity?.SavePaymentSessionAsync == null || identity.PlatformId != options.AppId)
        {
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var db = _users.AsSugarClient();
        var weChatApplicationId = options.AppId;
        if (weChatApplicationId is not { Length: > 0 and <= 128 })
        {
            RecordRejection("微信应用标识无效");
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(GamePlayerOrderErrorCode.NotConfigured, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.NotConfigured));
        }

        var payer = identity.PayerDigest;
        ClientRequestTrace.Current?.Step("查询订单微信绑定");
        var binding = await db.Queryable<GameWeChatMiniGameBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                                                                                              row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.IsEnabled == true && row.IsDeleted == false);
        if (request.BindVerifiedAccount)
        {
            ClientRequestTrace.Current?.Step("验证订单账号会话");
            var bearer = context.Request.Headers.Authorization.ToString();
            var account = bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await _tokenIssuer.ValidateAsync(bearer[7..].Trim())
                : ClientApiTokenValidationResponse.Fail;
            string? rejection = null;
            if (!account.IsValid || account.Provider != "Email" || account.UserId <= 0)
            {
                rejection = "缺少有效独立账号证明";
            }
            else
            {
                if (applicationId <= 0 || account.ApplicationId != applicationId)
                {
                    rejection = "应用归属不一致";
                }
                else
                {
                    if (binding != null && binding.UserId != account.UserId)
                    {
                        rejection = "付款人已绑定其他账号";
                    }
                    else
                    {
                        if (await _users.AsQueryable().Where(row => row.Id == account.UserId && row.Status == GameUserStatus.Active).CountAsync() != 1)
                        {
                            rejection = "未找到唯一有效账号";
                        }
                    }
                }
            }

            if (rejection != null)
            {
                RecordRejection(rejection);
                return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
            }

            if (binding == null)
            {
                try
                {
                    ClientRequestTrace.Current?.Step("新增订单微信绑定");
                    binding = await db.Insertable(new GameWeChatMiniGameBindingEntity
                    {
                        ApplicationId = applicationId, UserId = account.UserId,
                        WeChatApplicationId = options.AppId, PayerDigest = payer, VerificationSource = "code2Session+emailPassword",
                        IsEnabled = true, IsDeleted = false
                    }).ExecuteReturnEntityAsync();
                }
                catch (Exception exception) when (GamePlayerOrderStorage.IsUniqueViolation(exception))
                {
                    binding = await db.Queryable<GameWeChatMiniGameBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                                                                                                      row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.UserId == account.UserId &&
                                                                                                      row.IsEnabled == true && row.IsDeleted == false);
                    if (binding == null)
                    {
                        RecordRejection("唯一约束冲突且无法确认同一归属");
                    }
                }
            }
        }

        ClientRequestTrace.Current?.Step("查询订单账号");
        var user = binding == null ? null : await _users.AsQueryable().FirstAsync(row => row.Id == binding.UserId);
        if (user == null)
        {
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (user.Status == GameUserStatus.Deleted)
        {
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AccountErrorCode.AccountDeleting, ErrorLocalizer.Localize(AccountErrorCode.AccountDeleting));
        }

        if (user.Status != GameUserStatus.Active)
        {
            return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Error(AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        var sessionKeyId = "u2-session-" + Guid.NewGuid().ToString("N");
        context.Response.Headers.CacheControl = "no-store";
        ClientRequestTrace.Current?.Step("签发订单令牌");
        var token = await _tokenIssuer.IssueAsync(user, "WeChatPurchase", applicationId, sessionKeyId, packageId);
        ClientRequestTrace.Current?.Step("签发订单会话密钥");
        var sessionKey = await _sessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId, packageId);
        // 微信不告知 session_key 的确切有效期：按官方说明取保守值，过期后必须重新登录才能继续支付。
        await identity.SavePaymentSessionAsync(user.Id, token.ExpireTime, context.RequestAborted);

        return HttpJsonResultData<GamePlayerOrderAuthorizeResponse>.Success(new GamePlayerOrderAuthorizeResponse
        {
            ApplicationId = applicationId.ToString(CultureInfo.InvariantCulture),
            Players = await PlayerOptionsAsync(user.Id, applicationId),
            AccessToken = token.Token,
            ExpireAt = token.ExpireTime,
            SessionKeyId = sessionKey.Kid,
            UserId = user.Id.ToString(CultureInfo.InvariantCulture),
            SessionKeySecret = sessionKey.Secret
        });
    }

    private async Task<List<GamePlayerOrderPlayerOptionResponse>> PlayerOptionsAsync(long userId, long applicationId)
    {
        var db = _users.AsSugarClient();
        ClientRequestTrace.Current?.Step("查询订单玩家");
        var players = await db.Queryable<GamePlayerEntity>().Where(player => player.UserId == userId && player.IsEnabled == true && player.IsDeleted == false &&
                                                                             SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == player.AreaId && area.ApplicationId == applicationId &&
                                                                                                                                  area.IsDeleted == false && area.IsEnabled == true).Any()).OrderBy(player => player.Id).ToListAsync();
        ClientRequestTrace.Current?.Step("查询订单策略");
        var policies = await db.Queryable<GamePlayerOrderPolicyEntity>().Where(policy => policy.ApplicationId == applicationId).ToListAsync();
        var result = new List<GamePlayerOrderPlayerOptionResponse>();
        foreach (var player in players)
        {
            var policy = GamePlayerOrderPolicyService.SelectEffectivePolicy(policies, player.AreaId);
            if (policy == null || string.IsNullOrWhiteSpace(policy.CatalogVersion))
            {
                continue;
            }

            result.Add(new GamePlayerOrderPlayerOptionResponse
            {
                IsSandbox = player.IsSandbox, PlayerId = player.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = player.AreaId.ToString(CultureInfo.InvariantCulture), CatalogVersion = policy.CatalogVersion
            });
        }

        return result;
    }
}