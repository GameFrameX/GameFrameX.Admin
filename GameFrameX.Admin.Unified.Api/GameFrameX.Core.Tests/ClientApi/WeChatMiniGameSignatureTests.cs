using System.Security.Cryptography;
using System.Text;
using GameFrameX.Payment.WechatMiniGame;
using Xunit;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 微信小游戏虚拟支付签名的向量测试：服务端 pay_sig 与消息推送签名使用微信官方文档给出的公开向量；
/// 其余签名按官方公式自校验，确保实现与文档算法一致而不是与自身实现一致。
/// </summary>
public sealed class WeChatMiniGameSignatureTests
{
    [Fact]
    public void ServerPaySig_MatchesOfficialDocumentVector()
    {
        // 官方文档《虚拟支付签名》示例：app_key=12345，uri=/wxa/game/getbalance，post_body 为该接口示例体（含空格）。
        // 关键点：参与签名的必须是实际发送的请求体字节，因此这里逐字使用文档给出的那一份正文。
        const string postBody = "{\"offer_id\": \"12345678\", \"openid\": \"oUrsfxxxxxxxxxx\", \"ts\": 1668136271, \"zone_id\": \"1\", \"env\": 0}";

        var signature = WeChatMiniGameSignature.ComputePaySig("12345", "/wxa/game/getbalance", postBody);

        Assert.Equal("11bac6388871d29c055c7d16fbe42e8d646855b666faf89b15c815218b1b23bd", signature);
    }

    [Fact]
    public void MessagePushSignature_MatchesOfficialDocumentVectors()
    {
        // 官方文档《消息推送》明文模式示例。
        Assert.Equal("899cf89e464efb63f54ddac96b0a0a235f53aa78",
            WeChatMiniGameSignature.ComputePushSignature("AAAAA", "1714037059", "486452656", null));
        // 官方文档《消息推送》URL 验证示例。
        Assert.Equal("f464b24fc39322e44b38aa78f5edd27bd1441696",
            WeChatMiniGameSignature.ComputePushSignature("AAAAA", "1714036504", "1514711492", null));
    }

    [Fact]
    public void MessagePushSignature_SafeMode_UsesEncryptField()
    {
        var plain = WeChatMiniGameSignature.ComputePushSignature("AAAAA", "1714037059", "486452656", null);
        var safe = WeChatMiniGameSignature.ComputePushSignature("AAAAA", "1714037059", "486452656", "cipher-text");
        Assert.NotEqual(plain, safe);
    }

    [Fact]
    public void ClientPaySig_FollowsDocumentFormula()
    {
        const string signData = "{\"mode\":\"goods\",\"offerId\":\"123\",\"buyQuantity\":1,\"env\":0,\"currencyType\":\"CNY\",\"platform\":\"android\",\"zoneId\":\"1\",\"productId\":\"testproductId\",\"goodsPrice\":10,\"outTradeNo\":\"xxxxxx\",\"attach\":\"testdata\"}";

        var signature = WeChatMiniGameSignature.ComputeClientPaySig("app-key", signData);

        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("app-key"), Encoding.UTF8.GetBytes("requestMidasPaymentGameItem&" + signData))).ToLowerInvariant();
        Assert.Equal(expected, signature);
    }

    [Fact]
    public void ClientSignature_FollowsDocumentFormula()
    {
        const string signData = "{\"mode\":\"goods\",\"outTradeNo\":\"PO1\"}";

        var signature = WeChatMiniGameSignature.ComputeClientSignature("session-key", signData);

        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("session-key"), Encoding.UTF8.GetBytes(signData))).ToLowerInvariant();
        Assert.Equal(expected, signature);
    }

    [Fact]
    public void PayEventSig_FollowsDocumentFormula()
    {
        const string payload = "{\"OpenId\":\"o1\",\"Env\":0,\"OutTradeNo\":\"PO1\"}";

        var signature = WeChatMiniGameSignature.ComputePayEventSig("app-key", "minigame_game_pay_goods_deliver_notify", payload);

        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("app-key"), Encoding.UTF8.GetBytes("minigame_game_pay_goods_deliver_notify&" + payload))).ToLowerInvariant();
        Assert.Equal(expected, signature);
    }

    [Fact]
    public void DecryptPushMessage_RejectsForeignApplicationId_AndAcceptsOwnPayload()
    {
        // 构造安全模式密文：random(16B) + msg_len(4B) + msg + appid。
        const string wechatApplicationId = "wxba5fad812f8e6fb9";
        var encodingAesKey = Convert.ToBase64String(Enumerable.Range(0, 32).Select(index => (byte)index).ToArray());
        var message = "{\"ToUserName\":\"gh_x\",\"MsgType\":\"event\"}";
        var plain = new byte[16];
        RandomNumberGenerator.Fill(plain);
        var length = BitConverter.GetBytes(message.Length);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(length);
        }

        var payload = plain.Concat(length).Concat(Encoding.UTF8.GetBytes(message)).Concat(Encoding.UTF8.GetBytes(wechatApplicationId)).ToArray();
        var key = Convert.FromBase64String(encodingAesKey.PadRight(encodingAesKey.Length + ((4 - encodingAesKey.Length % 4) % 4), '='));
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            aes.Mode = CipherMode.CBC;
            aes.IV = key[..16];
            aes.Padding = PaddingMode.None;
            var pad = (byte)(32 - payload.Length % 32);
            payload = payload.Concat(Enumerable.Repeat(pad, pad)).ToArray();
            using (var encryptor = aes.CreateEncryptor())
            {
                var cipher = encryptor.TransformFinalBlock(payload, 0, payload.Length);

                var decrypted = WeChatMiniGameSignature.DecryptPushMessage(encodingAesKey, Convert.ToBase64String(cipher), wechatApplicationId);

                Assert.Equal(message, decrypted);
                Assert.Throws<FormatException>(() => WeChatMiniGameSignature.DecryptPushMessage(encodingAesKey, Convert.ToBase64String(cipher), "wxOTHERAPPID000000"));
            }
        }
    }
}
