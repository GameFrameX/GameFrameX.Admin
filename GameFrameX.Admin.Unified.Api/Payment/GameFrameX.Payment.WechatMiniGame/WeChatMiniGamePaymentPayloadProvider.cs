using GameFrameX.Core.Logging;
using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏道具直购的载荷提供者：按官方文档生成 signData、paySig 与 signature。
/// 缺少可用配置、没有有效会话、订单不是人民币或订单绑定失败时返回 null（渠道不可用），绝不伪造载荷，也不把未签名的数据交给客户端。
/// </summary>
/// <remarks>
/// Payment payload provider of the WeChat mini-game goods purchase: it produces signData, paySig and signature according to the official documentation.
/// It returns null (channel unavailable) when no usable options exist, when there is no valid session, when the order is not in CNY or when the order cannot be bound; it never forges a payload nor hands unsigned data to the client.
/// </remarks>
public sealed class WeChatMiniGamePaymentPayloadProvider : IPurchasePaymentPayloadProvider
{
    private const string ChannelName = "wechatminigame";
    private readonly IGamePlayerOrderChannelBinding _binding;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;

    /// <summary>
    /// 创建提供者。
    /// </summary>
    /// <remarks>
    /// Creates the provider.
    /// </remarks>
    /// <param name="optionsProvider">虚拟支付配置读取 / Virtual payment options provider</param>
    /// <param name="sessionStore">会话存储 / Session store</param>
    /// <param name="binding">订单付款人与商户作用域绑定 / Order payer and merchant scope binding</param>
    public WeChatMiniGamePaymentPayloadProvider(IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, IGamePlayerOrderChannelBinding binding)
    {
        _binding = binding;
        _optionsProvider = optionsProvider;
        _sessionStore = sessionStore;
    }

    /// <summary>
    /// 支付渠道名称，固定为 "wechatminigame"。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, which is fixed to "wechatminigame".
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string Channel => ChannelName;

    /// <summary>
    /// 为直连订单生成支付载荷。以下情况返回 null（渠道不可用）：应用与环境没有可用配置、订单账号不是非负整数、
    /// 没有带 openid 与 session_key 的会话、订单币种不是 CNY、或付款人摘要与商户作用域绑定订单失败。
    /// 会话读取与订单绑定抛出的异常直接向上传递。
    /// </summary>
    /// <remarks>
    /// Creates the payment payload for a direct purchase order. It returns null (channel unavailable) when the application and environment have no usable options,
    /// when the order account is not a non-negative integer, when no session with an openid and session key exists, when the order currency is not CNY,
    /// or when binding the payer digest and merchant scope to the order fails. Exceptions thrown by the session look-up and the order binding propagate to the caller.
    /// </remarks>
    /// <param name="order">直连订单的渠道视图 / Channel view of the direct purchase order</param>
    /// <param name="httpClient">宿主提供的 HTTP 客户端，当前实现未使用 / Host-provided HTTP client, currently unused</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>包含 version、channel、mode、productId、outTradeNo、signData、paySig、signature 的 JSON 对象；渠道不可用时为 null / A JSON object holding version, channel, mode, productId, outTradeNo, signData, paySig and signature, or null when the channel is unavailable</returns>
    public async Task<JsonElement?> CreatePayloadAsync(PurchasePaymentOrder order, HttpClient httpClient, CancellationToken cancellationToken)
    {
        ClientRequestTrace.Current?.Step("读取订单绑定的支付版本");
        var options = _optionsProvider.FindBound(order.ApplicationId, order.SourcePackageId, order.EffectivePackageId, order.Environment, order.PaymentConfigVersionId);
        if (options == null || !options.IsUsable())
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("解析付款账号");
        long userId;
        // 订单账号必须是纯数字的玩家主键，才能据此定位会话。
        if (!long.TryParse(order.AccountId, NumberStyles.None, CultureInfo.InvariantCulture, out userId))
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("复查载荷签发会话");
        var session = await _sessionStore.FindLatestAsync(order.ApplicationId, order.SourcePackageId, options.AppId, userId, cancellationToken);
        // 仅支持人民币；没有有效会话或 openid 时无法计算用户登录态签名。
        ClientRequestTrace.Current?.Step("校验载荷会话和币种", $"会话存在={session != null} 人民币={order.Currency == "CNY"}");
        if (session == null || string.IsNullOrEmpty(session.OpenId) || string.IsNullOrEmpty(session.SessionKey) || order.Currency != "CNY")
            // 没有有效 session_key 时无法计算用户登录态签名：宁可让渠道不可用，也不让客户端带无效签名去支付。
        {
            return null;
        }

        var digest = WeChatMiniGameSignature.PayerDigest(options.AppId, session.OpenId);
        // 签发载荷前先把付款人摘要与商户作用域绑定到订单，绑定失败即视为渠道不可用。
        ClientRequestTrace.Current?.Step("绑定订单付款人与商户");
        if (!await _binding.TryBindAsync(order, digest, options.MerchantScope, cancellationToken))
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("签发微信支付载荷");
        var signData = BuildSignData(options, order);
        var paySig = WeChatMiniGameSignature.ComputeClientPaySig(options.AppKey, signData);
        var signature = WeChatMiniGameSignature.ComputeClientSignature(session.SessionKey, signData);
        return JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(new
        {
            version = 1,
            channel = ChannelName,
            mode = "goods",
            productId = order.ProductId,
            outTradeNo = order.PublicOrderId,
            signData,
            paySig,
            signature
        }, JsonSerializerOptions.Default));
    }

    /// <summary>
    /// 生成支付原串：字段与顺序固定，签名与下发给客户端的必须是同一串原文。
    /// 购买数量固定为 1，金额取订单的最小货币单位金额，env 沙盒为 1、正式为 0。
    /// </summary>
    /// <remarks>
    /// Builds the payment source string: its fields and their order are fixed, and the same text must be used for signing and handed to the client.
    /// The purchase quantity is fixed to 1, the amount is the minor currency unit amount of the order, and env is 1 for sandbox and 0 for release.
    /// </remarks>
    /// <param name="options">虚拟支付配置 / Virtual payment options</param>
    /// <param name="order">直连订单的渠道视图 / Channel view of the direct purchase order</param>
    /// <returns>支付原串 / Payment source string</returns>
    internal static string BuildSignData(WeChatMiniGameOptions options, PurchasePaymentOrder order)
    {
        return JsonHelper.Serialize(new
        {
            mode = "goods",
            offerId = options.OfferId,
            buyQuantity = 1,
            env = options.Environment == "sandbox" ? 1 : 0,
            currencyType = order.Currency,
            platform = options.Platform,
            zoneId = options.ZoneId,
            productId = order.ProductId,
            goodsPrice = order.AmountMinor,
            outTradeNo = order.PublicOrderId
        }, JsonSerializerOptions.Default);
    }
}