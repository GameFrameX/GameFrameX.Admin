using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏道具直购的载荷提供者：按官方文档生成 signData、paySig 与 signature。
/// 缺少凭据、没有有效会话或商品号不在目录时返回 null（渠道不可用），绝不伪造载荷，也不把未签名的数据交给客户端。
/// </summary>
public sealed class WeChatMiniGamePaymentPayloadProvider : IPurchasePaymentPayloadProvider
{
    private const string ChannelName = "wechatminigame";
    private readonly IPurchaseOrderChannelBinding _binding;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessionStore;

    /// <summary>
    /// 创建提供者。
    /// </summary>
    /// <param name="optionsProvider">虚拟支付配置读取 / Virtual payment options provider</param>
    /// <param name="sessionStore">会话存储 / Session store</param>
    /// <param name="binding">订单付款人与商户作用域绑定 / Order payer and merchant scope binding</param>
    public WeChatMiniGamePaymentPayloadProvider(IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessionStore, IPurchaseOrderChannelBinding binding)
    {
        _binding = binding;
        _optionsProvider = optionsProvider;
        _sessionStore = sessionStore;
    }

    /// <inheritdoc />
    public string Channel => ChannelName;

    /// <inheritdoc />
    public async Task<JsonElement?> CreatePayloadAsync(PurchasePaymentOrder order, HttpClient httpClient, CancellationToken cancellationToken)
    {
        var options = _optionsProvider.Find(order.ApplicationId, order.Environment);
        if (options == null || !options.IsUsable())
        {
            return null;
        }

        long userId;
        if (!long.TryParse(order.AccountId, NumberStyles.None, CultureInfo.InvariantCulture, out userId))
        {
            return null;
        }

        var session = await _sessionStore.FindLatestAsync(order.ApplicationId, order.Environment, userId, cancellationToken);
        if (session == null || string.IsNullOrEmpty(session.OpenId) || string.IsNullOrEmpty(session.SessionKey) || order.Currency != "CNY")
        {
            // 没有有效 session_key 时无法计算用户登录态签名：宁可让渠道不可用，也不让客户端带无效签名去支付。
            return null;
        }

        var digest = WeChatMiniGameSignature.PayerDigest(options.AppId, session.OpenId);
        if (!await _binding.TryBindAsync(order, digest, options.MerchantScope, cancellationToken)) return null;

        var signData = BuildSignData(options, order);
        var paySig = WeChatMiniGameSignature.ComputeClientPaySig(options.AppKey, signData);
        var signature = WeChatMiniGameSignature.ComputeClientSignature(session.SessionKey, signData);
        return JsonSerializer.SerializeToElement(new
        {
            version = 1,
            channel = ChannelName,
            mode = "goods",
            productId = order.ProductId,
            outTradeNo = order.PublicOrderId,
            signData,
            paySig,
            signature,
        });
    }

    /// <summary>
    /// 生成支付原串：字段与顺序固定，签名与下发给客户端的必须是同一串原文。
    /// </summary>
    /// <param name="options">虚拟支付配置 / Virtual payment options</param>
    /// <param name="order">订单 / Order</param>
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
            outTradeNo = order.PublicOrderId,
        }, JsonSerializerOptions.Default);
    }
}
