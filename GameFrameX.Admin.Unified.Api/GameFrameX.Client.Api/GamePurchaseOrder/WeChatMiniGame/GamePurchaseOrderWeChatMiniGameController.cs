using GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame.Dto;
using GameFrameX.Core.Localization.Errors;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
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

namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付接入：登录（code2Session）与会话签发。
/// 登录按微信官方文档实现；没有配置凭据或会话时按不可用处理，不伪造任何渠道事实。
/// </summary>
public sealed class GamePurchaseOrderWeChatMiniGameController : BaseController
{
    private readonly SqlSugarRepository<GameUserEntity> _users;
    private readonly IWeChatMiniGameIdentityClient _identityClient;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;
    private readonly ClientApiTokenIssuer _tokenIssuer;
    private readonly ClientApiSessionKeyIssuer _sessionKeyIssuer;
    private readonly ILogger<GamePurchaseOrderWeChatMiniGameController>? _logger;

    /// <summary>
    /// 创建控制器。
    /// </summary>
    /// <param name="users">玩家账号仓储 / Player account repository</param>
    /// <param name="identityClient">微信身份服务 / WeChat identity client</param>
    /// <param name="optionsProvider">虚拟支付配置读取 / Virtual payment options provider</param>
    /// <param name="sessionStore">会话存储 / Session store</param>
    /// <param name="tokenIssuer">访问令牌签发 / Access token issuer</param>
    /// <param name="sessionKeyIssuer">会话密钥签发 / Session key issuer</param>
    /// <param name="logger">账号绑定审计日志。</param>
    public GamePurchaseOrderWeChatMiniGameController(SqlSugarRepository<GameUserEntity> users, IWeChatMiniGameIdentityClient identityClient,
        IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, ClientApiTokenIssuer tokenIssuer,
        ClientApiSessionKeyIssuer sessionKeyIssuer, ILogger<GamePurchaseOrderWeChatMiniGameController>? logger = null)
    {
        _logger = logger;
        _users = users;
        _identityClient = identityClient;
        _optionsProvider = optionsProvider;
        _sessionStore = sessionStore;
        _tokenIssuer = tokenIssuer;
        _sessionKeyIssuer = sessionKeyIssuer;
    }

    /// <summary>
    /// 微信小游戏登录：用 code2Session 验证 code 换取 openid 与 session_key，再签发 Admin 访问令牌与会话密钥。
    /// 只有验证通过且已绑定该 openid 的账号可以登录；未绑定账号按“外部身份尚无可验证的登录凭证”拒绝。
    /// </summary>
    /// <param name="request">登录请求 / Login request</param>
    /// <returns>访问令牌、会话密钥标识与玩家账号 / Access token, session key id and player account</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<WeChatMiniGameLoginResponse>), 200)]
    public async Task<HttpJsonResultData<WeChatMiniGameLoginResponse>> Login([FromBody] WeChatMiniGameLoginRequest request)
    {
        long applicationId;
        var packageId = request.PackageId;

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
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        try
        {
            applicationId = await new ApplicationRuntimeResolver(_users.AsSugarClient())
                .RequireAsync(HttpContext, packageId, null);
        }
        catch (BadHttpRequestException exception)
        {
            RecordRejection(exception.StatusCode == StatusCodes.Status403Forbidden ? "应用归属不可判定" : "分包归属不可判定");
            // 缺少可信应用上下文按归属不可判定；分包不可信按包身份不成立。
            if (exception.StatusCode == StatusCodes.Status403Forbidden)
            {
                return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)PurchaseOrderErrorCode.ScopeMismatch, ErrorLocalizer.Localize(PurchaseOrderErrorCode.ScopeMismatch));
            }

            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var options = _optionsProvider.FindForPackage(applicationId, packageId);
        if (options == null || options.RequirePurchaseEnvelope || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(GameFrameX.Core.Service.Business.SecretCrypto.KeyEnvironmentVariable)))
        {
            RecordRejection("微信配置缺失或无法唯一确定");
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)PurchaseOrderErrorCode.NotConfigured, ErrorLocalizer.Localize(PurchaseOrderErrorCode.NotConfigured));
        }

        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 256)
        {
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var identity = await _identityClient.CodeToSessionAsync(options, request.Code, HttpContext.RequestAborted);
        if (!identity.Success || string.IsNullOrEmpty(identity.OpenId) || string.IsNullOrEmpty(identity.SessionKey))
        {
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
        }

        var db = _users.AsSugarClient();
        var weChatApplicationId = options.AppId;
        if (weChatApplicationId is not { Length: > 0 and <= 128 })
        {
            RecordRejection("微信应用标识无效");
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)PurchaseOrderErrorCode.NotConfigured, ErrorLocalizer.Localize(PurchaseOrderErrorCode.NotConfigured));
        }

        var payer = WeChatMiniGameSignature.PayerDigest(weChatApplicationId, identity.OpenId);
        var binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                                                                                              row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.IsEnabled == true && row.IsDeleted == false);
        if (request.BindVerifiedAccount)
        {
            var bearer = Request.Headers.Authorization.ToString();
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
                return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AuthErrorCode.AuthorizeInvalid, ErrorLocalizer.Localize(AuthErrorCode.AuthorizeInvalid));
            }

            if (binding == null)
            {
                try
                {
                    binding = await db.Insertable(new GamePurchaseWeChatBindingEntity
                    {
                        ApplicationId = applicationId, UserId = account.UserId,
                        WeChatApplicationId = options.AppId, PayerDigest = payer, VerificationSource = "code2Session+emailPassword",
                        IsEnabled = true, IsDeleted = false
                    }).ExecuteReturnEntityAsync();
                }
                catch (Exception exception) when (PurchaseOrderService.IsUniqueViolation(exception))
                {
                    binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                                                                                                      row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.UserId == account.UserId &&
                                                                                                      row.IsEnabled == true && row.IsDeleted == false);
                    if (binding == null)
                    {
                        RecordRejection("唯一约束冲突且无法确认同一归属");
                    }
                }
            }
        }

        var user = binding == null ? null : await _users.AsQueryable().FirstAsync(row => row.Id == binding.UserId);
        if (user == null)
        {
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AccountErrorCode.AccountNotFound, ErrorLocalizer.Localize(AccountErrorCode.AccountNotFound));
        }

        if (user.Status == GameUserStatus.Deleted)
        {
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AccountErrorCode.AccountDeleting, ErrorLocalizer.Localize(AccountErrorCode.AccountDeleting));
        }

        if (user.Status != GameUserStatus.Active)
        {
            return HttpJsonResultData<WeChatMiniGameLoginResponse>.Error((int)AccountErrorCode.AccountDisabled, ErrorLocalizer.Localize(AccountErrorCode.AccountDisabled));
        }

        var sessionKeyId = "u2-session-" + Guid.NewGuid().ToString("N");
        Response.Headers.CacheControl = "no-store";
        var token = await _tokenIssuer.IssueAsync(user, "WeChatPurchase", applicationId, sessionKeyId, packageId);
        var sessionKey = await _sessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId, packageId);
        // 微信不告知 session_key 的确切有效期：按官方说明取保守值，过期后必须重新登录才能继续支付。
        await _sessionStore.SaveAsync(applicationId, packageId, options.AppId, user.Id, identity.OpenId, identity.SessionKey, identity.UnionId,
            token.ExpireTime, HttpContext.RequestAborted);

        return HttpJsonResultData<WeChatMiniGameLoginResponse>.Success(new WeChatMiniGameLoginResponse
        {
            ApplicationId = applicationId.ToString(CultureInfo.InvariantCulture),
            Roles = await RoleOptionsAsync(user.Id, applicationId),
            AccessToken = token.Token,
            ExpireAt = token.ExpireTime,
            SessionKeyId = sessionKey.Kid,
            UserId = user.Id.ToString(CultureInfo.InvariantCulture),
            SessionKeySecret = sessionKey.Secret,
        });
    }

    private async Task<List<WeChatPurchaseRoleOptionResponse>> RoleOptionsAsync(long userId, long applicationId)
    {
        var db = _users.AsSugarClient();
        var roles = await db.Queryable<GameRoleEntity>().Where(role => role.UserId == userId && role.IsDeleted == false &&
                                                                       SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == role.AreaId && area.ApplicationId == applicationId &&
                                                                                                                            area.IsDeleted == false && area.IsEnabled == true).Any()).OrderBy(role => role.Id).ToListAsync();
        var policies = await db.Queryable<GamePurchaseOrderPolicyEntity>().Where(policy => policy.ApplicationId == applicationId).ToListAsync();
        var result = new List<WeChatPurchaseRoleOptionResponse>();
        foreach (var role in roles)
        {
            var policy = policies.FirstOrDefault(p => p.AreaId == role.AreaId) ?? policies.FirstOrDefault(p => p.AreaId == 0);
            if (policy == null || string.IsNullOrWhiteSpace(policy.CatalogVersion))
            {
                continue;
            }

            result.Add(new WeChatPurchaseRoleOptionResponse
            {
                IsSandbox = role.IsSandbox, PlayerId = role.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = role.AreaId.ToString(CultureInfo.InvariantCulture), CatalogVersion = policy.CatalogVersion
            });
        }

        return result;
    }
}
