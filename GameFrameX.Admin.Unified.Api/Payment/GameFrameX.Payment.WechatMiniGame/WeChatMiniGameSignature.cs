using System.Security.Cryptography;
using System.Text;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付的签名算法（仅依据微信官方文档实现，不含任何推测）：
/// <list type="bullet">
/// <item>客户端 paySig：<c>hex(hmac_sha256(appKey, "requestMidasPaymentGameItem" + "&amp;" + signData))</c>。</item>
/// <item>客户端 signature（用户登录态）：<c>hex(hmac_sha256(session_key, signData))</c>。</item>
/// <item>服务端 pay_sig：<c>hex(hmac_sha256(appKey, uri + "&amp;" + post_body))</c>，uri 不带查询串，post_body 必须与实际请求体逐字节相同。</item>
/// <item>发货推送 PayEventSig：<c>hex(hmac_sha256(appKey, event + "&amp;" + payload))</c>，event 为推送事件名，payload 为 MiniGame.Payload 原文。</item>
/// <item>消息推送签名：明文模式 <c>sha1(字典序拼接 token、timestamp、nonce)</c>；安全模式 <c>sha1(字典序拼接 token、timestamp、nonce、encrypt)</c>。</item>
/// </list>
/// </summary>
/// <remarks>
/// Signature algorithms of WeChat mini-game virtual payment (implemented strictly from the official WeChat documentation, without any guesswork):
/// <list type="bullet">
/// <item>Client paySig: <c>hex(hmac_sha256(appKey, "requestMidasPaymentGameItem" + "&amp;" + signData))</c>.</item>
/// <item>Client signature (user login state): <c>hex(hmac_sha256(session_key, signData))</c>.</item>
/// <item>Server pay_sig: <c>hex(hmac_sha256(appKey, uri + "&amp;" + post_body))</c>, where uri carries no query string and post_body must be byte-identical to the request body actually sent.</item>
/// <item>Delivery push PayEventSig: <c>hex(hmac_sha256(appKey, event + "&amp;" + payload))</c>, where event is the push event name and payload is the raw MiniGame.Payload text.</item>
/// <item>Message push signature: plaintext mode <c>sha1(sorted concatenation of token, timestamp, nonce)</c>; safe mode <c>sha1(sorted concatenation of token, timestamp, nonce, encrypt)</c>.</item>
/// </list>
/// </remarks>
public static class WeChatMiniGameSignature
{
    /// <summary>客户端道具直购的支付方法名，参与客户端 paySig 计算。</summary>
    /// <remarks>The payment method name of the client goods purchase, which takes part in the client paySig computation.</remarks>
    /// <value>支付方法名 / Payment method name</value>
    public const string ClientPayMethod = "requestMidasPaymentGameItem";

    /// <summary>
    /// 计算客户端 paySig。
    /// </summary>
    /// <remarks>
    /// Computes the client paySig.
    /// </remarks>
    /// <param name="appKey">米大师 AppKey / Midas AppKey</param>
    /// <param name="signData">支付原串 / Payment source string</param>
    /// <returns>小写十六进制签名 / Lower-case hex signature</returns>
    public static string ComputeClientPaySig(string appKey, string signData)
    {
        return HexHmacSha256(appKey, ClientPayMethod + "&" + signData);
    }

    /// <summary>
    /// 计算客户端用户登录态签名 signature。
    /// </summary>
    /// <remarks>
    /// Computes the client user login signature.
    /// </remarks>
    /// <param name="sessionKey">玩家 session_key / Player session key</param>
    /// <param name="signData">支付原串 / Payment source string</param>
    /// <returns>小写十六进制签名 / Lower-case hex signature</returns>
    public static string ComputeClientSignature(string sessionKey, string signData)
    {
        return HexHmacSha256(sessionKey, signData);
    }

    /// <summary>
    /// 计算服务端支付接口的 pay_sig。
    /// </summary>
    /// <remarks>
    /// Computes the pay_sig of a server-side payment API call.
    /// </remarks>
    /// <param name="appKey">米大师 AppKey / Midas AppKey</param>
    /// <param name="uri">接口路径（不带查询串） / API path without query string</param>
    /// <param name="postBody">实际发送的请求体原文 / Exact request body</param>
    /// <returns>小写十六进制签名 / Lower-case hex signature</returns>
    public static string ComputePaySig(string appKey, string uri, string postBody)
    {
        return HexHmacSha256(appKey, uri + "&" + postBody);
    }

    /// <summary>
    /// 计算发货推送事件的 PayEventSig。
    /// </summary>
    /// <remarks>
    /// Computes the PayEventSig of a delivery push event.
    /// </remarks>
    /// <param name="appKey">米大师 AppKey / Midas AppKey</param>
    /// <param name="eventName">推送事件名 / Push event name</param>
    /// <param name="payload">MiniGame.Payload 原文 / MiniGame.Payload text</param>
    /// <returns>小写十六进制签名 / Lower-case hex signature</returns>
    public static string ComputePayEventSig(string appKey, string eventName, string payload)
    {
        return HexHmacSha256(appKey, eventName + "&" + payload);
    }

    /// <summary>
    /// 计算消息推送签名。明文模式传 encrypt 为 null；安全模式传密文。
    /// </summary>
    /// <remarks>
    /// Computes the message push signature. Pass a null encrypt in plaintext mode and the cipher text in safe mode.
    /// </remarks>
    /// <param name="token">消息推送 Token / Message push token</param>
    /// <param name="timestamp">URL 参数 timestamp / URL timestamp parameter</param>
    /// <param name="nonce">URL 参数 nonce / URL nonce parameter</param>
    /// <param name="encrypt">安全模式密文；明文模式为 null / Cipher text in safe mode, null in plaintext mode</param>
    /// <returns>小写十六进制 sha1 签名 / Lower-case hex sha1 signature</returns>
    public static string ComputePushSignature(string token, string timestamp, string nonce, string? encrypt)
    {
        // 各段按 ordinal 字典序排序后直接拼接，与微信的签名规则一致。
        var parts = encrypt == null
            ? new[] { token, timestamp, nonce }
            : new[] { token, timestamp, nonce, encrypt };
        Array.Sort(parts, StringComparer.Ordinal);
        var payload = string.Concat(parts);
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 解密安全模式消息体：AES-256-CBC，密钥为 EncodingAESKey 补 "=" 后 Base64 解码，明文结构为 random(16B) + msg_len(4B, 网络字节序) + msg + appid。
    /// 解密后校验密文长度、消息填充、消息长度与 微信应用标识，任一不符即拒绝。
    /// </summary>
    /// <remarks>
    /// Decrypts a safe mode message: AES-256-CBC with the key obtained by padding the EncodingAESKey with "=" and Base64-decoding it, and a plain structure of random(16B) + msg_len(4B, network byte order) + msg + appid.
    /// The cipher length, message padding, message length and application identifier are checked after decryption, and any mismatch is rejected.
    /// </remarks>
    /// <param name="encodingAesKey">消息加解密密钥 / Message encoding AES key</param>
    /// <param name="encrypt">密文 Base64 / Base64 cipher text</param>
    /// <param name="expectedApplicationId">期望的小程序 微信应用标识；不匹配时拒绝 / Expected mini game 微信应用标识, rejected on mismatch</param>
    /// <returns>解密后的 JSON 文本 / Decrypted JSON text</returns>
    /// <exception cref="FormatException">密钥或密文不是合法 Base64、密钥长度不是 32 字节，或解密后的长度、填充、消息长度、微信应用标识 校验失败时抛出 / Thrown when the key or cipher text is not valid Base64, the key is not 32 bytes long, or the decrypted length, padding, message length or 微信应用标识 check fails</exception>
    /// <exception cref="CryptographicException">密文长度不是 AES 块大小的整数倍、无法解密时抛出 / Thrown when the cipher length is not a multiple of the AES block size and the cipher cannot be decrypted</exception>
    public static string DecryptPushMessage(string encodingAesKey, string encrypt, string expectedApplicationId)
    {
        var key = Convert.FromBase64String(encodingAesKey.PadRight(encodingAesKey.Length + (4 - encodingAesKey.Length % 4) % 4, '='));
        if (key.Length != 32)
        {
            throw new FormatException("EncodingAESKey 解码后必须是 32 字节");
        }

        var cipher = Convert.FromBase64String(encrypt);
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            aes.Mode = CipherMode.CBC;
            aes.IV = key[..16];
            aes.Padding = PaddingMode.None;
            using (var decryptor = aes.CreateDecryptor())
            {
                var plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                if (plain.Length == 0 || plain.Length % 32 != 0)
                {
                    throw new FormatException("密文长度非法");
                }

                var padding = plain[^1];
                if (padding < 1 || padding > 32 || plain.AsSpan(plain.Length - padding).IndexOfAnyExcept(padding) >= 0)
                {
                    throw new FormatException("消息填充非法");
                }

                var length = plain.Length - padding;
                var wechatApplicationId = Encoding.UTF8.GetBytes(expectedApplicationId);
                if (length < 20 + wechatApplicationId.Length)
                {
                    throw new FormatException("消息长度非法");
                }

                var messageLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(plain.AsSpan(16, 4));
                if (messageLength != length - 20 - wechatApplicationId.Length || !plain.AsSpan(length - wechatApplicationId.Length, wechatApplicationId.Length).SequenceEqual(wechatApplicationId))
                {
                    throw new FormatException("消息长度或 微信应用标识 不匹配");
                }

                return Encoding.UTF8.GetString(plain, 20, messageLength);
            }
        }
    }

    /// <summary>
    /// 计算付款人摘要：应用标识与 openid 以冒号拼接后的 SHA-256 大写十六进制。
    /// </summary>
    /// <remarks>
    /// Computes the payer digest: the upper-case SHA-256 hex of the application identifier and the openid joined with a colon.
    /// </remarks>
    /// <param name="wechatApplicationId">小游戏 微信应用标识 / Mini-game 微信应用标识</param>
    /// <param name="openId">微信 openid / WeChat openid</param>
    /// <returns>付款人摘要 / Payer digest</returns>
    public static string PayerDigest(string wechatApplicationId, string openId)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wechatApplicationId + ":" + openId)));
    }

    private static string HexHmacSha256(string key, string message)
    {
        return Convert.ToHexString(Core.SignatureAuth.CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key), message)).ToLowerInvariant();
    }
}