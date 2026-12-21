using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏发货推送的验签与解析：不依赖 HTTP、MVC 或数据库。宿主回调读取请求后调用本类，再按结果落库。
/// 消息推送验签、发货事件校验与 URL 登记挑战校验都只返回结果对象，不抛出校验异常。
/// </summary>
/// <remarks>
/// Signature verification and payload parsing of WeChat mini-game delivery pushes. It depends on neither HTTP, MVC nor the database:
/// the host callback reads the request, calls this class and persists the verified fact.
/// Message push verification, delivery event verification and the URL registration challenge check all return result objects instead of throwing.
/// </remarks>
public static class WeChatMiniGameDeliveryPushVerifier
{
    /// <summary>
    /// 校验微信消息推送签名并还原消息原文：安全模式先验 msg_signature 再解密并核对应用标识；明文模式直接以请求体为消息。
    /// </summary>
    /// <remarks>
    /// Verifies the WeChat message push signature and restores the message text. Safe mode validates <c>msg_signature</c> first and then
    /// decrypts and checks the application identifier; plaintext mode uses the request body as the message.
    /// </remarks>
    /// <param name="options">该应用的虚拟支付配置 / Virtual payment options of the application</param>
    /// <param name="body">请求体原文 / Raw request body</param>
    /// <param name="timestamp">URL 参数 timestamp / URL timestamp parameter</param>
    /// <param name="nonce">URL 参数 nonce / URL nonce parameter</param>
    /// <param name="signature">URL 参数 signature（明文模式） / URL signature parameter (plaintext mode)</param>
    /// <param name="msgSignature">URL 参数 msg_signature（安全模式） / URL msg_signature parameter (safe mode)</param>
    /// <returns>验签结果；成功时携带消息原文 / Verification result, carrying the message text on success</returns>
    public static WeChatMiniGamePushVerification VerifyPush(WeChatMiniGameOptions options, string body, string timestamp, string nonce, string signature,
        string msgSignature)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("Encrypt", out var encrypted))
            {
                if (string.IsNullOrEmpty(msgSignature) || string.IsNullOrEmpty(options.MessagePushEncodingAesKey))
                {
                    return new WeChatMiniGamePushVerification { Failure = "安全模式消息缺少 msg_signature 或未配置 EncodingAESKey" };
                }

                var cipherText = encrypted.GetString() ?? string.Empty;
                var expected = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, cipherText);
                if (!FixedTimeEquals(expected, msgSignature))
                {
                    return new WeChatMiniGamePushVerification { Failure = "消息推送签名校验失败" };
                }

                return new WeChatMiniGamePushVerification
                {
                    Success = true,
                    Message = WeChatMiniGameSignature.DecryptPushMessage(options.MessagePushEncodingAesKey, cipherText, options.AppId),
                };
            }

            if (!string.IsNullOrEmpty(options.MessagePushEncodingAesKey)) return new WeChatMiniGamePushVerification { Failure = "该入口要求安全模式" };
            var plaintextExpected = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, null);
            if (!FixedTimeEquals(plaintextExpected, signature))
            {
                return new WeChatMiniGamePushVerification { Failure = "消息推送签名校验失败" };
            }

            return new WeChatMiniGamePushVerification { Success = true, Message = body };
        }
        catch (Exception exception) when (exception is FormatException or JsonException or InvalidOperationException or CryptographicException)
        {
            return new WeChatMiniGamePushVerification { Failure = "消息体解析失败" };
        }
    }

    /// <summary>
    /// 校验发货事件的 PayEventSig 并解析发货载荷，产出渠道权威给出的支付事实；任何一步失败都返回对应的失败原因。
    /// 只接受道具直购（游戏内）发货事件，并要求道具数量为 1、分区与交易环境同配置一致。
    /// </summary>
    /// <remarks>
    /// Verifies the PayEventSig of the delivery event and parses its payload into the payment facts the channel authoritatively provides;
    /// any failed step returns its failure reason. Only the in-game goods delivery event is accepted, and the goods quantity must be 1
    /// while the zone and trade environment must match the options.
    /// </remarks>
    /// <param name="options">该应用的虚拟支付配置 / Virtual payment options of the application</param>
    /// <param name="message">验签通过后的消息原文 / Message text whose push signature was verified</param>
    /// <returns>发货校验结果；成功时携带支付事实，失败时携带失败原因 / Delivery verification result, carrying the payment facts on success or the failure reason</returns>
    public static WeChatMiniGameDeliveryVerification VerifyDelivery(WeChatMiniGameOptions options, string message)
    {
        string eventName;
        string payload;
        string payEventSig;
        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            eventName = root.TryGetProperty("Event", out var eventElement) ? eventElement.GetString() ?? string.Empty : string.Empty;
            if (eventName != WeChatMiniGameDeliveryEvents.InGameDeliveryEvent)
            {
                // 仅接受道具直购（游戏内）发货事件，其它事件类型直接拒绝。
                return Failed("不支持的事件类型");
            }

            if (!root.TryGetProperty("MiniGame", out var miniGame))
            {
                return Failed("缺少 MiniGame 节点");
            }

            payload = miniGame.TryGetProperty("Payload", out var payloadElement) ? payloadElement.GetString() ?? string.Empty : string.Empty;
            payEventSig = miniGame.TryGetProperty("PayEventSig", out var sigElement) ? sigElement.GetString() ?? string.Empty : string.Empty;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Failed("消息体解析失败");
        }

        var expected = WeChatMiniGameSignature.ComputePayEventSig(options.AppKey, eventName, payload);
        if (!FixedTimeEquals(expected, payEventSig))
        {
            return Failed("PayEventSig 校验失败");
        }

        string outTradeNo;
        long actualPrice;
        string transactionId;
        int env;
        string productId;
        string payer;
        try
        {
        // 验签通过后才解析载荷，取出订单号、金额、商品与交易号。
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            outTradeNo = root.TryGetProperty("OutTradeNo", out var tradeNo) ? tradeNo.GetString() ?? string.Empty : string.Empty;
            actualPrice = root.TryGetProperty("GoodsInfo", out var goods) && goods.TryGetProperty("ActualPrice", out var price) && price.TryGetInt64(out var value) ? value : 0;
            productId = root.TryGetProperty("GoodsInfo", out var goodsInfo) && goodsInfo.TryGetProperty("ProductId", out var product) ? product.GetString() ?? string.Empty : string.Empty;
            transactionId = root.TryGetProperty("WeChatPayInfo", out var payInfo) && payInfo.TryGetProperty("TransactionId", out var transaction) ? transaction.GetString() ?? string.Empty : string.Empty;
            payer = root.GetProperty("OpenId").GetString() ?? string.Empty;
            // 道具数量必须为 1，且分区必须与配置一致。
            if (goods.GetProperty("Quantity").GetInt32() != 1 || goods.GetProperty("ZoneId").GetString() != options.ZoneId)
                return Failed("道具数量或分区不匹配");
            env = root.TryGetProperty("Env", out var envElement) && envElement.TryGetInt32(out var envValue) ? envValue : -1;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Failed("发货载荷解析失败");
        }

        // 载荷里的交易环境必须与配置一致，否则即使签名正确也不采纳。
        if (string.IsNullOrEmpty(outTradeNo) || actualPrice <= 0 || string.IsNullOrEmpty(transactionId) || string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(payer) || env != (options.Environment == "sandbox" ? 1 : 0))
        {
            return Failed("发货载荷缺少订单号或金额");
        }

        return new WeChatMiniGameDeliveryVerification
        {
            Success = true,
            Fact = new WeChatMiniGameDeliveryFact
            {
                OutTradeNo = outTradeNo,
                AmountMinor = actualPrice,
                TransactionId = transactionId,
                ProductId = productId,
                PayerDigest = WeChatMiniGameSignature.PayerDigest(options.AppId, payer),
                Environment = env == 1 ? "sandbox" : "release",
            },
        };
    }

    /// <summary>
    /// 校验微信回调 URL 登记挑战的参数与签名：timestamp 须可解析为整数，nonce 与 echostr 须非空且不超长，签名须常量时间相等。
    /// </summary>
    /// <remarks>
    /// Validates the parameters and signature of the WeChat callback URL registration challenge: the timestamp must parse as an integer,
    /// nonce and echostr must be non-empty and within their length limits, and the signature must match in constant time.
    /// </remarks>
    /// <param name="options">该应用的虚拟支付配置 / Virtual payment options of the application</param>
    /// <param name="timestamp">URL 参数 timestamp / URL timestamp parameter</param>
    /// <param name="nonce">URL 参数 nonce / URL nonce parameter</param>
    /// <param name="echo">URL 参数 echostr / URL echostr parameter</param>
    /// <param name="signature">URL 参数 signature / URL signature parameter</param>
    /// <returns>校验通过返回 <c>true</c>，否则返回 <c>false</c> / <c>true</c> when the challenge is valid; otherwise <c>false</c></returns>
    public static bool VerifyUrlChallenge(WeChatMiniGameOptions options, string timestamp, string nonce, string echo, string signature)
    {
        if (!long.TryParse(timestamp, out _) || string.IsNullOrEmpty(nonce) || nonce.Length > 256 ||
            string.IsNullOrEmpty(echo) || echo.Length > 1024 ||
            !FixedTimeEquals(WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, null), signature))
            return false;
        return true;
    }

    private static WeChatMiniGameDeliveryVerification Failed(string reason)
    {
        return new WeChatMiniGameDeliveryVerification { Failure = reason };
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
    }
}

/// <summary>
/// 消息推送验签结果。
/// </summary>
/// <remarks>
/// Result of a message push verification.
/// </remarks>
public sealed class WeChatMiniGamePushVerification
{
    /// <summary>验签是否通过。</summary>
    /// <remarks>Whether the verification passed.</remarks>
    /// <value>验签是否通过 / Whether the verification passed</value>
    public bool Success { get; init; }

    /// <summary>失败原因，文案即微信应答里的 ErrMsg；成功时为 null。</summary>
    /// <remarks>Failure reason, used verbatim as ErrMsg in the WeChat acknowledgement; null on success.</remarks>
    /// <value>失败原因 / Failure reason</value>
    public string? Failure { get; init; }

    /// <summary>验签通过后的消息原文：明文模式为请求体，安全模式为解密结果。</summary>
    /// <remarks>Message text after a successful verification: the request body in plaintext mode, the decrypted text in safe mode.</remarks>
    /// <value>消息原文 / Message text</value>
    public string? Message { get; init; }
}

/// <summary>
/// 发货推送里由微信权威给出的支付事实。
/// </summary>
/// <remarks>
/// Payment facts authoritatively provided by WeChat in a delivery push.
/// </remarks>
public sealed class WeChatMiniGameDeliveryFact
{
    /// <summary>渠道回调携带的商户单号（本服务生成的公开单号）。</summary>
    /// <remarks>Merchant order number carried by the callback (the public order identifier issued here).</remarks>
    /// <value>商户单号 / Merchant order number</value>
    public string OutTradeNo { get; init; } = string.Empty;

    /// <summary>实付金额（整数最小货币单位）。</summary>
    /// <remarks>Amount paid in integer minor currency units.</remarks>
    /// <value>实付金额（最小货币单位） / Amount paid in minor currency units</value>
    public long AmountMinor { get; init; }

    /// <summary>渠道交易号。</summary>
    /// <remarks>Channel transaction identifier.</remarks>
    /// <value>渠道交易号 / Channel transaction identifier</value>
    public string TransactionId { get; init; } = string.Empty;

    /// <summary>回调携带的商品编号。</summary>
    /// <remarks>Product identifier carried by the callback.</remarks>
    /// <value>商品编号 / Product identifier</value>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>付款人摘要（由应用标识与 openid 派生）。</summary>
    /// <remarks>Payer digest derived from the application identifier and the openid.</remarks>
    /// <value>付款人摘要 / Payer digest</value>
    public string PayerDigest { get; init; } = string.Empty;

    /// <summary>由载荷 Env 推导的交易环境："sandbox" 或 "release"。</summary>
    /// <remarks>Trade environment derived from the payload Env: "sandbox" or "release".</remarks>
    /// <value>交易环境 / Trade environment</value>
    public string Environment { get; init; } = string.Empty;
}

/// <summary>
/// 发货事件校验结果。
/// </summary>
/// <remarks>
/// Result of a delivery event verification.
/// </remarks>
public sealed class WeChatMiniGameDeliveryVerification
{
    /// <summary>校验是否通过。</summary>
    /// <remarks>Whether the verification passed.</remarks>
    /// <value>校验是否通过 / Whether the verification passed</value>
    public bool Success { get; init; }

    /// <summary>失败原因，文案即微信应答里的 ErrMsg；成功时为 null。</summary>
    /// <remarks>Failure reason, used verbatim as ErrMsg in the WeChat acknowledgement; null on success.</remarks>
    /// <value>失败原因 / Failure reason</value>
    public string? Failure { get; init; }

    /// <summary>校验通过后的支付事实；失败时为 null。</summary>
    /// <remarks>Payment fact after a successful verification; null on failure.</remarks>
    /// <value>支付事实 / Payment fact</value>
    public WeChatMiniGameDeliveryFact? Fact { get; init; }
}
