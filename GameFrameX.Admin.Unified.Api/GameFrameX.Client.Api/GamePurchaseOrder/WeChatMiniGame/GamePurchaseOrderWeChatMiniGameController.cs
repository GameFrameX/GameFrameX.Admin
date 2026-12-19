using System.Globalization;
using System.Security.Cryptography;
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
    public const string InGameDeliveryEvent = "minigame_game_pay_goods_deliver_notify";

    /// <summary>道具直购（商城）发货推送事件名。</summary>
    public const string MallDeliveryEvent = "minigame_h5_goods_deliver_notify";

    private readonly SqlSugarRepository<GameUserEntity> _users;
    private readonly IWeChatMiniGameIdentityClient _identityClient;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;
    private readonly ClientApiTokenIssuer _tokenIssuer;
    private readonly ClientApiSessionKeyIssuer _sessionKeyIssuer;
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
    public GamePurchaseOrderWeChatMiniGameController(SqlSugarRepository<GameUserEntity> users, IWeChatMiniGameIdentityClient identityClient,
        IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, ClientApiTokenIssuer tokenIssuer,
        ClientApiSessionKeyIssuer sessionKeyIssuer, PurchaseOrderPaymentService paymentService)
    {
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
        try
        {
            applicationId = await new ApplicationRuntimeResolver(_users.AsSugarClient())
                .RequireAsync(HttpContext, PaymentOptionSettingProvider.GetCurrentPackageId(HttpContext), null);
        }
        catch (BadHttpRequestException)
        {
            return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.ScopeMismatch, "应用归属不可判定");
        }

        var options = _optionsProvider.FindForPackage(applicationId, PaymentOptionSettingProvider.GetCurrentPackageId(HttpContext));
        if (options == null || options.RequirePurchaseEnvelope || !options.IsUsable() || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(GameFrameX.Core.Service.Business.SecretCrypto.KeyEnvironmentVariable)))
        {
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

        var packageId = PaymentOptionSettingProvider.GetCurrentPackageId(HttpContext);
        if (packageId is not > 0) return GameApiResult.Error<WeChatMiniGameLoginResponse>(PurchaseOrderErrorCode.ScopeMismatch, "缺少有效分包");
        var db = _users.AsSugarClient();
        var payer = WeChatMiniGameSignature.PayerDigest(options.AppId, identity.OpenId);
        var binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
            row.WeChatAppId == options.AppId && row.PayerDigest == payer && row.IsEnabled == true && row.IsDeleted == false);
        if (request.BindVerifiedAccount)
        {
            var bearer = Request.Headers.Authorization.ToString();
            var account = bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? await _tokenIssuer.ValidateAsync(bearer[7..].Trim()) : ClientApiTokenValidationResponse.Fail;
            if (!account.IsValid || account.Provider != "Email" || account.ApplicationId != applicationId ||
                (binding != null && binding.UserId != account.UserId) ||
                !await _users.AsQueryable().AnyAsync(row => row.Id == account.UserId && row.Status == GameUserStatus.Active))
                return GameApiResult.Error<WeChatMiniGameLoginResponse>(AuthErrorCode.AuthorizeInvalid, "缺少独立账号证明或绑定冲突");
            if (binding == null)
            {
                try
                {
                    binding = await db.Insertable(new GamePurchaseWeChatBindingEntity { ApplicationId = applicationId, UserId = account.UserId,
                        WeChatAppId = options.AppId, PayerDigest = payer, VerificationSource = "code2Session+emailPassword",
                        IsEnabled = true, IsDeleted = false }).ExecuteReturnEntityAsync();
                }
                catch (Exception exception) when (PurchaseOrderService.IsUniqueViolation(exception))
                {
                    binding = await db.Queryable<GamePurchaseWeChatBindingEntity>().FirstAsync(row => row.ApplicationId == applicationId &&
                        row.WeChatAppId == options.AppId && row.PayerDigest == payer && row.UserId == account.UserId &&
                        row.IsEnabled == true && row.IsDeleted == false);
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
        var token = await _tokenIssuer.IssueAsync(user, "WeChatPurchase", applicationId, sessionKeyId, packageId, options.Environment);
        var sessionKey = await _sessionKeyIssuer.IssueAsync(token.ExpireTime, applicationId, sessionKeyId);
        // 微信不告知 session_key 的确切有效期：按官方说明取保守值，过期后必须重新登录才能继续支付。
        await _sessionStore.SaveAsync(applicationId, options.Environment, user.Id, identity.OpenId, identity.SessionKey, identity.UnionId,
            token.ExpireTime, HttpContext.RequestAborted);

        return HttpJsonResultData<WeChatMiniGameLoginResponse>.Success(new WeChatMiniGameLoginResponse
        {
            ApplicationId = applicationId.ToString(CultureInfo.InvariantCulture),
            Environment = options.Environment,
            Roles = await RoleOptionsAsync(user.Id, applicationId, options.Environment),
            AccessToken = token.Token,
            ExpireAt = token.ExpireTime,
            SessionKeyId = sessionKey.Kid,
            UserId = user.Id.ToString(CultureInfo.InvariantCulture),
            SessionKeySecret = sessionKey.Secret,
        });
    }

    private async Task<List<WeChatPurchaseRoleOption>> RoleOptionsAsync(long userId, long applicationId, string environment)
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
            if (policy?.Environment != environment || string.IsNullOrWhiteSpace(policy.CatalogVersion)) continue;
            result.Add(new WeChatPurchaseRoleOption { PlayerId = role.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = role.AreaId.ToString(CultureInfo.InvariantCulture), CatalogVersion = policy.CatalogVersion });
        }
        return result;
    }

    /// <summary>
    /// 道具直购发货推送验真：先校验微信消息推送签名（安全模式还要解密并核对 AppId），再校验 PayEventSig，
    /// 最后把支付事实按官方字段落库。只有事实已持久记录才回包成功；未绑定或金额不符时按官方约定返回失败让微信重试，由对账补齐。
    /// </summary>
    /// <returns>微信约定的应答 JSON / WeChat acknowledgement JSON</returns>
    [PublicCallbackEndpoint("wechat", "payment")]
    [RequestSizeLimit(65536)]
    [HttpPost("{packageId:long?}")]
    public async Task<IActionResult> NotifyGoodsDelivery()
    {
        var options = await ResolvePushOptionsAsync();
        if (options == null) return DeliveryFailure("微信小游戏消息推送未配置");

        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        }

        var timestamp = Request.Query["timestamp"].ToString();
        var nonce = Request.Query["nonce"].ToString();
        var plainSignature = Request.Query["signature"].ToString();
        var messageSignature = Request.Query["msg_signature"].ToString();
        string message;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("Encrypt", out var encrypted))
            {
                if (string.IsNullOrEmpty(messageSignature) || string.IsNullOrEmpty(options.MessagePushEncodingAesKey))
                {
                    return DeliveryFailure("安全模式消息缺少 msg_signature 或未配置 EncodingAESKey");
                }

                var cipherText = encrypted.GetString() ?? string.Empty;
                var expected = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, cipherText);
                if (!FixedTimeEquals(expected, messageSignature))
                {
                    return DeliveryFailure("消息推送签名校验失败");
                }

                message = WeChatMiniGameSignature.DecryptPushMessage(options.MessagePushEncodingAesKey, cipherText, options.AppId);
            }
            else
            {
                if (!string.IsNullOrEmpty(options.MessagePushEncodingAesKey)) return DeliveryFailure("该入口要求安全模式");
                var expected = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, null);
                if (!FixedTimeEquals(expected, plainSignature))
                {
                    return DeliveryFailure("消息推送签名校验失败");
                }

                message = body;
            }
        }
        catch (Exception exception) when (exception is FormatException or JsonException or InvalidOperationException or CryptographicException)
        {
            return DeliveryFailure("消息体解析失败");
        }

        return await HandleDeliveryAsync(options, message);
    }

    /// <summary>Verify WeChat's URL registration challenge on the same callback URL.</summary>
    [PublicCallbackEndpoint("wechat", "payment")]
    [ActionName(nameof(NotifyGoodsDelivery))]
    [HttpGet("{packageId:long?}")]
    public async Task<IActionResult> VerifyGoodsDeliveryUrl()
    {
        var options = await ResolvePushOptionsAsync();
        var timestamp = Request.Query["timestamp"].ToString();
        var nonce = Request.Query["nonce"].ToString();
        var echo = Request.Query["echostr"].ToString();
        if (options == null || !long.TryParse(timestamp, out _) || string.IsNullOrEmpty(nonce) || nonce.Length > 256 ||
            string.IsNullOrEmpty(echo) || echo.Length > 1024 || Request.Query["echostr"].Count != 1 ||
            !FixedTimeEquals(WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, null), Request.Query["signature"].ToString()))
            return StatusCode(403);
        Response.Headers.CacheControl = "no-store";
        return Content(echo, "text/plain", Encoding.UTF8);
    }

    private async Task<WeChatMiniGameOptions?> ResolvePushOptionsAsync()
    {
        var database = _users.AsSugarClient();
        var packageId = HttpContext.Request.RouteValues.TryGetValue("packageId", out var route) && long.TryParse(route?.ToString(), out var parsed)
            ? parsed
            : 0;
        var package = packageId > 0
            ? await database.Queryable<GameAppPackageEntity>().FirstAsync(row => row.Id == packageId && row.IsEnabled == true && row.IsDeleted == false)
            : null;
        var options = package == null ? null : _optionsProvider.FindForPackage(package.ApplicationId, packageId);
        return options != null && options.IsUsable() && !string.IsNullOrEmpty(options.MessagePushToken) ? options : null;
    }

    private async Task<IActionResult> HandleDeliveryAsync(WeChatMiniGameOptions options, string message)
    {
        string eventName;
        string payload;
        string payEventSig;
        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            eventName = root.TryGetProperty("Event", out var eventElement) ? eventElement.GetString() ?? string.Empty : string.Empty;
            if (eventName != InGameDeliveryEvent)
            {
                // 非道具直购发货事件：按微信约定回成功，避免无意义重试。
                return DeliveryFailure("不支持的事件类型");
            }

            if (!root.TryGetProperty("MiniGame", out var miniGame))
            {
                return DeliveryFailure("缺少 MiniGame 节点");
            }

            payload = miniGame.TryGetProperty("Payload", out var payloadElement) ? payloadElement.GetString() ?? string.Empty : string.Empty;
            payEventSig = miniGame.TryGetProperty("PayEventSig", out var sigElement) ? sigElement.GetString() ?? string.Empty : string.Empty;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return DeliveryFailure("消息体解析失败");
        }

        var applicationId = options.ApplicationId;

        var expected = WeChatMiniGameSignature.ComputePayEventSig(options.AppKey, eventName, payload);
        if (!FixedTimeEquals(expected, payEventSig))
        {
            return DeliveryFailure("PayEventSig 校验失败");
        }

        string outTradeNo;
        long actualPrice;
        string transactionId;
        int env;
        string productId;
        string payer;
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            outTradeNo = root.TryGetProperty("OutTradeNo", out var tradeNo) ? tradeNo.GetString() ?? string.Empty : string.Empty;
            actualPrice = root.TryGetProperty("GoodsInfo", out var goods) && goods.TryGetProperty("ActualPrice", out var price) && price.TryGetInt64(out var value) ? value : 0;
            productId = root.TryGetProperty("GoodsInfo", out var goodsInfo) && goodsInfo.TryGetProperty("ProductId", out var product) ? product.GetString() ?? string.Empty : string.Empty;
            transactionId = root.TryGetProperty("WeChatPayInfo", out var payInfo) && payInfo.TryGetProperty("TransactionId", out var transaction) ? transaction.GetString() ?? string.Empty : string.Empty;
            payer = root.GetProperty("OpenId").GetString() ?? string.Empty;
            if (goods.GetProperty("Quantity").GetInt32() != 1 || goods.GetProperty("ZoneId").GetString() != options.ZoneId)
                return DeliveryFailure("道具数量或分区不匹配");
            env = root.TryGetProperty("Env", out var envElement) && envElement.TryGetInt32(out var envValue) ? envValue : -1;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return DeliveryFailure("发货载荷解析失败");
        }

        if (string.IsNullOrEmpty(outTradeNo) || actualPrice <= 0 || string.IsNullOrEmpty(transactionId) || string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(payer) || env != (options.Environment == "sandbox" ? 1 : 0))
        {
            return DeliveryFailure("发货载荷缺少订单号或金额");
        }

        var environment = env == 1 ? "sandbox" : "release";
        var fact = new PurchaseOrderPaymentFact
        {
            Channel = "wechatminigame",
            MerchantScope = options.MerchantScope,
            OutTradeNo = outTradeNo,
            ProviderTransactionId = transactionId,
            ProductId = productId,
            PayerDigest = WeChatMiniGameSignature.PayerDigest(options.AppId, payer),
            AmountMinor = actualPrice,
            Currency = "CNY",
            // The signed goods-delivery event has no payment completion timestamp.
            PaidAt = 0,

        };
        var outcome = await _paymentService.ConfirmPaidAsync(applicationId, environment, fact);
        if (outcome.Result == PurchaseOrderTransactionResult.Confirmed || outcome.Result == PurchaseOrderTransactionResult.Duplicate)
        {
            return outcome.Order?.DeliveryState == PurchaseOrderDeliveryState.Settled ? DeliverySuccess() : DeliveryFailure("等待游戏服持久回执");
        }

        // 未绑定、金额不符或串单：按官方约定返回失败，微信会在其重试窗口内再次投递；对账负责最终补齐。
        return DeliveryFailure("支付事实未确认：" + outcome.Result);
    }

    private static IActionResult DeliverySuccess()
    {
        return new ContentResult { Content = "{\"ErrCode\":0,\"ErrMsg\":\"Success\"}", ContentType = "application/json", StatusCode = 200 };
    }

    private static IActionResult DeliveryFailure(string reason)
    {
        var payload = JsonSerializer.Serialize(new { ErrCode = 99999, ErrMsg = reason });
        return new ContentResult { Content = payload, ContentType = "application/json", StatusCode = 200 };
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
    }
}
