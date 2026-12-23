using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Result;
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
/// 微信小游戏虚拟支付接入：verified 登录（code2Session）、发货推送验真与支付确认落库。
/// 登录与推送都按微信官方文档实现；没有配置凭据或会话时按不可用处理，不伪造任何渠道事实。
/// </summary>
public sealed class GamePurchaseOrderWeChatMiniGameController : BaseController
{
    /// <summary>道具直购（游戏内）发货推送事件名。</summary>
    public const string InGameDeliveryEvent = WeChatMiniGameDeliveryEvents.InGameDeliveryEvent;

    /// <summary>道具直购（商城）发货推送事件名。</summary>
    public const string MallDeliveryEvent = WeChatMiniGameDeliveryEvents.MallDeliveryEvent;

    private readonly SqlSugarRepository<GameUserEntity> _users;
    private readonly IWeChatMiniGameIdentityClient _identityClient;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;
    private readonly ClientApiTokenIssuer _tokenIssuer;
    private readonly ClientApiSessionKeyIssuer _sessionKeyIssuer;
    private readonly ILogger<GamePurchaseOrderWeChatMiniGameController>? _logger;
    private readonly PurchaseOrderPaymentService _paymentService;

    /// <summary>
    /// 创建控制器。
    /// </summary>
    /// <param name="users">玩家账号仓储 / Player account repository</param>
    /// <param name="identityClient">微信身份服务 / WeChat identity client</param>
    /// <param name="optionsProvider">虚拟支付配置读取 / Virtual payment options provider</param>
    /// <param name="sessionStore">会话存储 / Session store</param>
    /// <param name="tokenIssuer">访问令牌签发 / Access token issuer</param>
    /// <param name="sessionKeyIssuer">会话密钥签发 / Session key issuer</param>
    /// <param name="paymentService">支付确认服务 / Payment confirmation service</param>
    /// <param name="logger">未验付通知审计日志。</param>
    public GamePurchaseOrderWeChatMiniGameController(SqlSugarRepository<GameUserEntity> users, IWeChatMiniGameIdentityClient identityClient,
        IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, ClientApiTokenIssuer tokenIssuer,
        ClientApiSessionKeyIssuer sessionKeyIssuer, PurchaseOrderPaymentService paymentService, ILogger<GamePurchaseOrderWeChatMiniGameController>? logger = null)
    {
        _logger = logger;
        _users = users;
        _identityClient = identityClient;
        _optionsProvider = optionsProvider;
        _sessionStore = sessionStore;
        _tokenIssuer = tokenIssuer;
        _sessionKeyIssuer = sessionKeyIssuer;
        _paymentService = paymentService;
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
        if (!string.Equals(request.ProtocolVersion, PurchaseOrderProtocolVersion.Current, StringComparison.Ordinal))
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.ProtocolMismatch, "协议版本不兼容");
        }

        long applicationId;
        var packageId = request.PackageId;
        void RecordRejection(string reason)
        {
            if (request.BindVerifiedAccount)
                { _logger?.LogWarning("微信绑定拒写，包 {PackageId}，原因 {Reason}", packageId, reason); }
        }

        if (packageId <= 0)
        {
            RecordRejection("缺少有效分包");
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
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
                return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.ScopeMismatch, "应用归属不可判定");
            }

            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var options = _optionsProvider.FindForPackage(applicationId, packageId);
        if (options == null || options.RequirePurchaseEnvelope || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(GameFrameX.Core.Service.Business.SecretCrypto.KeyEnvironmentVariable)))
        {
            RecordRejection("微信配置缺失或无法唯一确定");
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.NotConfigured, "微信小游戏虚拟支付未配置");
        }

        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 256)
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(AuthErrorCode.AuthorizeInvalid, "缺少有效微信登录凭证");
        }

        var identity = await _identityClient.CodeToSessionAsync(options, request.Code, HttpContext.RequestAborted);
        if (!identity.Success || string.IsNullOrEmpty(identity.OpenId) || string.IsNullOrEmpty(identity.SessionKey))
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(AuthErrorCode.AuthorizeInvalid, "微信登录校验失败");
        }

        var db = _users.AsSugarClient();
        var weChatApplicationId = options.AppId;
        if (weChatApplicationId is not { Length: > 0 and <= 128 })
        {
            RecordRejection("微信应用标识无效");
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.NotConfigured, "微信小游戏虚拟支付未配置");
        }
        var payer = WeChatMiniGameSignature.PayerDigest(weChatApplicationId, identity.OpenId);
        var binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
            row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.IsEnabled == true && row.IsDeleted == false);
        if (request.BindVerifiedAccount)
        {
            var bearer = Request.Headers.Authorization.ToString();
            var account = bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await _tokenIssuer.ValidateAsync(bearer[7..].Trim()) : ClientApiTokenValidationResponse.Fail;
            string? rejection = null;
            if (!account.IsValid || account.Provider != "Email" || account.UserId <= 0)
                { rejection = "缺少有效独立账号证明"; }
            else { if (applicationId <= 0 || account.ApplicationId != applicationId)
                { rejection = "应用归属不一致"; }
            else { if (binding != null && binding.UserId != account.UserId)
                { rejection = "付款人已绑定其他账号"; }
            else { if (await _users.AsQueryable().Where(row => row.Id == account.UserId && row.Status == GameUserStatus.Active).CountAsync() != 1)
                { rejection = "未找到唯一有效账号"; } } } }
            if (rejection != null)
            {
                RecordRejection(rejection);
                return GameApiResult.Error<WeChatMiniGameLoginResponse>(AuthErrorCode.AuthorizeInvalid, "缺少独立账号证明或绑定冲突");
            }
            if (binding == null)
            {
                try
                {
                    binding = await db.Insertable(new GamePurchaseWeChatBindingEntity { ApplicationId = applicationId, UserId = account.UserId,
                        WeChatApplicationId = options.AppId, PayerDigest = payer, VerificationSource = "code2Session+emailPassword",
                        IsEnabled = true, IsDeleted = false }).ExecuteReturnEntityAsync();
                }
                catch (Exception exception) when (PurchaseOrderService.IsUniqueViolation(exception))
                {
                    binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                        row.WeChatApplicationId == options.AppId && row.PayerDigest == payer && row.UserId == account.UserId &&
                        row.IsEnabled == true && row.IsDeleted == false);
                    if (binding == null)
                        { RecordRejection("唯一约束冲突且无法确认同一归属"); }
                }
            }
        }
        var user = binding == null ? null : await _users.AsQueryable().FirstAsync(row => row.Id == binding.UserId);
        if (user == null)
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(AccountErrorCode.AccountNotFound, "外部身份尚无可验证的登录凭证");
        }

        if (user.Status == GameUserStatus.Deleted)
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (user.Status != GameUserStatus.Active)
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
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

    private async Task<List<WeChatPurchaseRoleOption>> RoleOptionsAsync(long userId, long applicationId)
    {
        var db = _users.AsSugarClient();
        var roles = await db.Queryable<GameRoleEntity>().Where(role => role.UserId == userId && role.IsDeleted == false &&
            SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == role.AreaId && area.ApplicationId == applicationId &&
                area.IsDeleted == false && area.IsEnabled == true).Any()).OrderBy(role => role.Id).ToListAsync();
        var policies = await db.Queryable<GamePurchaseOrderPolicyEntity>().Where(policy => policy.ApplicationId == applicationId).ToListAsync();
        var result = new List<WeChatPurchaseRoleOption>();
        foreach (var role in roles)
        {
            var policy = policies.FirstOrDefault(p => p.AreaId == role.AreaId) ?? policies.FirstOrDefault(p => p.AreaId == 0);
            if (policy == null || string.IsNullOrWhiteSpace(policy.CatalogVersion)) { continue; }
            result.Add(new WeChatPurchaseRoleOption { IsSandbox = role.IsSandbox, PlayerId = role.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = role.AreaId.ToString(CultureInfo.InvariantCulture), CatalogVersion = policy.CatalogVersion });
        }
        return result;
    }

    /// <summary>
    /// 道具直购发货推送验真：先校验微信消息推送签名（安全模式还要解密并核对 微信应用标识），再校验 PayEventSig，
    /// 最后把支付事实按官方字段落库。只有事实已持久记录才回包成功；未绑定或金额不符时按官方约定返回失败让微信重试，由对账补齐。
    /// 验签与载荷解析由渠道程序集的 WeChatMiniGameDeliveryPushVerifier 完成，本动作只做 HTTP 读写与落库。
    /// </summary>
    /// <returns>微信约定的应答 JSON / WeChat acknowledgement JSON</returns>
    [PublicCallbackEndpoint("wechat", "payment")]
    [RequestSizeLimit(65536)]
    [HttpPost("~/{appId:long:min(1)}/{packageId:long:min(1)}/NotifyGoodsDelivery")]
    public async Task<IActionResult> NotifyGoodsDelivery()
    {
        var package = await ResolvePushPackageAsync();
        if (package == null) { return NotFound(); }
        var credentials = _optionsProvider.PushCredentials(package.ApplicationId, package.Id)
            .Where(c => !string.IsNullOrWhiteSpace(c.MessagePushToken))
            .DistinctBy(c => new { c.AppId, c.MessagePushToken, c.MessagePushEncodingAesKey }).ToList();
        if (credentials.Count == 0) { return NotFound(); }

        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        }

        var attempts = credentials.Select(c => new
        {
            Options = c,
            Push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(c, body, Request.Query[WeChatCallbackQueryFields.Timestamp].ToString(),
                Request.Query[WeChatCallbackQueryFields.Nonce].ToString(), Request.Query[WeChatCallbackQueryFields.Signature].ToString(), Request.Query[WeChatCallbackQueryFields.MessageSignature].ToString())
        }).ToList();
        if (attempts.Count == 1 && !attempts[0].Push.Success) { return DeliveryFailure(attempts[0].Push.Failure!); }
        var matches = attempts.Where(m => m.Push.Success).ToList();
        if (matches.Count != 1) { return DeliveryFailure("消息推送凭据无法唯一确定"); }
        var options = matches[0].Options;
        var push = matches[0].Push;

        // 外层验签完成。此处只提取定位信息，支付事实仍须原单对应的 PayEventSig 完整核验。
        string? orderId;
        try
        {
            using (var message = JsonDocument.Parse(push.Message!))
            {
                var root = message.RootElement;
                if (root.GetProperty(WeChatMiniGameDeliveryFields.Event).GetString() != WeChatMiniGameDeliveryEvents.InGameDeliveryEvent)
                    { return DeliveryFailure("不支持的事件类型"); }
                if (!root.TryGetProperty(WeChatMiniGameDeliveryFields.MiniGame, out var miniGame)) { return DeliveryFailure("缺少 MiniGame 节点"); }
                using (var payload = JsonDocument.Parse(miniGame.GetProperty(WeChatMiniGameDeliveryFields.Payload).GetString() ?? ""))
                {
                    orderId = payload.RootElement.GetProperty(WeChatMiniGameDeliveryFields.ExternalTradeNumber).GetString();
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return DeliveryFailure("发货载荷解析失败");
        }
        if (string.IsNullOrWhiteSpace(orderId) || options.PackageId is not > 0) { return DeliveryFailure("订单标识缺失"); }
        var sourcePackage = options.PackageId.Value;
        var app = options.ApplicationId;
        var order = await _users.AsSugarClient().Queryable<GamePurchaseOrderEntity>().FirstAsync(x =>
            x.ApplicationId == app && x.SourcePackageId == sourcePackage && x.PublicOrderId == orderId && x.Channel == "wechatminigame");
        if (order == null)
        {
            _logger?.LogWarning("小游戏支付推送无法绑定原单，应用 {ApplicationId} 来源包 {PackageId} 单号摘要 {OrderDigest}", app, sourcePackage, OrderDigest(orderId));
            return DeliveryFailure("订单不匹配");
        }
        if (order.ChannelConfigRevision is not > 0 || order.ChannelConfigRevision != order.PaymentConfigVersionId)
            { return DeliveryFailure("原单支付配置修订不匹配"); }
        var payment = _optionsProvider.FindBound(app, sourcePackage, order.EffectivePackageId, order.Environment, order.ChannelConfigRevision);
        if (payment == null || payment.AppId != options.AppId || payment.MessagePushToken != options.MessagePushToken ||
            payment.MessagePushEncodingAesKey != options.MessagePushEncodingAesKey || payment.MerchantScope != order.MerchantScope)
            { return DeliveryFailure("订单商户不匹配"); }
        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(payment, push.Message!);
        if (!delivery.Success || delivery.Fact == null) { return DeliveryFailure(delivery.Failure!); }

        var applicationId = options.ApplicationId;
        var fact = new PurchaseOrderPaymentFact
        {
            Channel = "wechatminigame",
            MerchantScope = payment.MerchantScope,
            OutTradeNo = delivery.Fact.OutTradeNo,
            ProviderTransactionId = delivery.Fact.TransactionId,
            ProductId = delivery.Fact.ProductId,
            PayerDigest = delivery.Fact.PayerDigest,
            AmountMinor = delivery.Fact.AmountMinor,
            Currency = "CNY",
            // The signed goods-delivery event has no payment completion timestamp.
            PaidAt = 0,

        };
        var outcome = await _paymentService.ConfirmPaidAsync(applicationId, delivery.Fact.Environment, fact);
        if (outcome.Result == PurchaseOrderTransactionResult.Confirmed || outcome.Result == PurchaseOrderTransactionResult.Duplicate)
        {
            return outcome.Order?.DeliveryState == PurchaseOrderDeliveryState.Settled ? DeliverySuccess() : DeliveryFailure("等待游戏服持久回执");
        }

        // 未绑定、金额不符或串单：按官方约定返回失败，微信会在其重试窗口内再次投递；对账负责最终补齐。
        return DeliveryFailure("支付事实未确认：" + outcome.Result);
    }

    /// <summary>Verify WeChat's URL registration challenge on the same callback URL.</summary>
    [PublicCallbackEndpoint("wechat", "payment")]
    [ActionName(nameof(NotifyGoodsDelivery))]
    [HttpGet("~/{appId:long:min(1)}/{packageId:long:min(1)}/NotifyGoodsDelivery")]
    public async Task<IActionResult> VerifyGoodsDeliveryUrl()
    {
        var package = await ResolvePushPackageAsync();
        var options = package == null ? null : _optionsProvider.FindForPackage(package.ApplicationId, package.Id);
        var timestamp = Request.Query[WeChatCallbackQueryFields.Timestamp].ToString();
        var nonce = Request.Query[WeChatCallbackQueryFields.Nonce].ToString();
        var echo = Request.Query[WeChatCallbackQueryFields.EchoString].ToString();
        if (options == null || Request.Query[WeChatCallbackQueryFields.EchoString].Count != 1 ||
            !WeChatMiniGameDeliveryPushVerifier.VerifyUrlChallenge(options, timestamp, nonce, echo, Request.Query[WeChatCallbackQueryFields.Signature].ToString()))
            { return StatusCode(403); }
        Response.Headers.CacheControl = "no-store";
        return Content(echo, "text/plain", Encoding.UTF8);
    }

    private async Task<GameAppPackageEntity?> ResolvePushPackageAsync()
    {
        var database = _users.AsSugarClient();
        var packageId = HttpContext.Request.RouteValues.TryGetValue(PublicCallbackRouteContext.PackageRouteKey, out var route) && long.TryParse(route?.ToString(), out var parsed)
            ? parsed
            : 0;
        var package = packageId > 0
            ? await database.Queryable<GameAppPackageEntity>().FirstAsync(row => row.Id == packageId && row.IsEnabled == true && row.IsDeleted == false)
            : null;
        if (HttpContext.Request.RouteValues.TryGetValue("appId", out var app) &&
            (!long.TryParse(app?.ToString(), out var id) || package?.ApplicationId != id)) { return null; }
        return package;
    }

    private static IActionResult DeliverySuccess()
    {
        return new ContentResult { Content = "{\"ErrCode\":0,\"ErrMsg\":\"Success\"}", ContentType = "application/json", StatusCode = 200 };
    }

    private static IActionResult DeliveryFailure(string reason)
    {
        var payload = JsonHelper.Serialize(new { ErrCode = 99999, ErrMsg = reason }, JsonSerializerOptions.Default);
        return new ContentResult { Content = payload, ContentType = "application/json", StatusCode = 200 };
    }

    private static string OrderDigest(string orderId) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(orderId)));
}
