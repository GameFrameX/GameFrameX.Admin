using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 微信小游戏发货推送验签的分支补测（全部离线，不触达微信）：安全模式（Encrypt + msg_signature）、非道具直购事件、
/// MiniGame 节点缺失、道具数量或分区不符、URL 校验的参数边界、失败文案原样到达微信应答，以及重复通知幂等。
/// 明文模式成功、明文签名篡改、未知订单与金额不符已由 WeChatMiniGameDeliveryTests 覆盖，这里只补缺口。
/// </summary>
public sealed class WeChatMiniGameDeliveryVerifierTests
{
    /// <summary>与 WeChatMiniGameDeliveryTests.Options() 写入的小游戏应用标识一致。</summary>
    private const string MiniGameApplicationIdentifier = "wxba5fad812f8e6fb9";
    private const string InGameEvent = "minigame_game_pay_goods_deliver_notify";
    private const string MallEvent = "minigame_h5_goods_deliver_notify";
    private const string Timestamp = "1800000000";
    private const string Nonce = "nonce-1";

    // ---------- VerifyPush：安全模式 ----------

    [Fact]
    public void VerifyPush_SafeMode_WithValidMessageSignature_ReturnsDecryptedMessage()
    {
        var options = SafeModeOptions();
        var message = SignedDelivery(options, JsonSerializer.Serialize(Payload("PO-SAFE-1")));
        var cipherText = EncryptPushMessage(options.MessagePushEncodingAesKey, MiniGameApplicationIdentifier, message).CipherText;
        var signature = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, cipherText);

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, JsonSerializer.Serialize(new { Encrypt = cipherText }), Timestamp, Nonce, string.Empty, signature);

        Assert.True(push.Success);
        Assert.Null(push.Failure);
        Assert.Equal(message, push.Message);
        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options, push.Message!);
        Assert.True(delivery.Success);
        Assert.Equal("PO-SAFE-1", delivery.Fact!.OutTradeNo);
    }

    [Fact]
    public void VerifyPush_SafeMode_WithWrongMessageSignature_IsRejectedBeforeDecryption()
    {
        var options = SafeModeOptions();
        var cipherText = EncryptPushMessage(options.MessagePushEncodingAesKey, MiniGameApplicationIdentifier, "{}").CipherText;

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, JsonSerializer.Serialize(new { Encrypt = cipherText }), Timestamp, Nonce, string.Empty,
            FlipLastCharacter(WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, cipherText)));

        Assert.False(push.Success);
        Assert.Equal("消息推送签名校验失败", push.Failure);
        Assert.Null(push.Message);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void VerifyPush_SafeMode_MissingMessageSignatureOrEncodingKey_Fails(bool configuredKey, bool withSignature)
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        if (configuredKey)
        {
            options.MessagePushEncodingAesKey = NewEncodingAesKey();
        }

        var cipherText = EncryptPushMessage(NewEncodingAesKey(), MiniGameApplicationIdentifier, "{}").CipherText;
        var messageSignature = withSignature ? WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, cipherText) : string.Empty;

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, JsonSerializer.Serialize(new { Encrypt = cipherText }), Timestamp, Nonce, string.Empty, messageSignature);

        Assert.False(push.Success);
        Assert.Equal("安全模式消息缺少 msg_signature 或未配置 EncodingAESKey", push.Failure);
    }

    [Fact]
    public void VerifyPush_SafeMode_EncryptedForAnotherApplication_FailsAsUnparsable()
    {
        var options = SafeModeOptions();
        var foreign = EncryptPushMessage(options.MessagePushEncodingAesKey, "wxOTHERAPPID000000", "{}").CipherText;

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, JsonSerializer.Serialize(new { Encrypt = foreign }), Timestamp, Nonce, string.Empty,
            WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, foreign));

        Assert.False(push.Success);
        Assert.Equal("消息体解析失败", push.Failure);
    }

    [Fact]
    public void VerifyPush_PlaintextBody_WhenSafeModeConfigured_RequiresSafeMode()
    {
        var options = SafeModeOptions();

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, "{}", Timestamp, Nonce,
            WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, null), string.Empty);

        Assert.False(push.Success);
        Assert.Equal("该入口要求安全模式", push.Failure);
    }

    [Fact]
    public void VerifyPush_MalformedJson_FailsAsUnparsable()
    {
        var options = WeChatMiniGameDeliveryTests.Options();

        var push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(options, "not-json", Timestamp, Nonce,
            WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, null), string.Empty);

        Assert.False(push.Success);
        Assert.Equal("消息体解析失败", push.Failure);
    }

    // ---------- VerifyDelivery：事件与载荷 ----------

    [Fact]
    public void VerifyDelivery_OtherEvent_IsRejected()
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        var payload = JsonSerializer.Serialize(Payload("PO-EVENT"));
        var message = DeliveryMessage(MallEvent, payload, WeChatMiniGameSignature.ComputePayEventSig(options.AppKey, MallEvent, payload));

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options, message);

        AssertRejection(delivery, "不支持的事件类型");
    }

    [Fact]
    public void VerifyDelivery_MissingMiniGameNode_IsRejected()
    {
        var message = JsonSerializer.Serialize(new Dictionary<string, object?> { ["Event"] = InGameEvent });

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(WeChatMiniGameDeliveryTests.Options(), message);

        AssertRejection(delivery, "缺少 MiniGame 节点");
    }

    [Theory]
    [InlineData(2, "1")]
    [InlineData(1, "2")]
    public void VerifyDelivery_QuantityOrZoneMismatch_IsRejected(int quantity, string zoneId)
    {
        var options = WeChatMiniGameDeliveryTests.Options();

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options,
            SignedDelivery(options, JsonSerializer.Serialize(Payload("PO-MISMATCH", quantity: quantity, zoneId: zoneId))));

        AssertRejection(delivery, "道具数量或分区不匹配");
    }

    [Fact]
    public void VerifyDelivery_MalformedPayload_IsRejectedAsUnparsable()
    {
        var options = WeChatMiniGameDeliveryTests.Options();

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options, SignedDelivery(options, "not-json"));

        AssertRejection(delivery, "发货载荷解析失败");
    }

    [Fact]
    public void VerifyDelivery_MissingOpenId_IsRejectedAsUnparsable()
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        var payload = Payload("PO-NO-PAYER");
        payload.Remove("OpenId");

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options, SignedDelivery(options, JsonSerializer.Serialize(payload)));

        AssertRejection(delivery, "发货载荷解析失败");
    }

    [Fact]
    public void VerifyDelivery_MissingGoodsInfo_IsRejectedAsUnparsable()
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        var payload = Payload("PO-NO-GOODS");
        payload.Remove("GoodsInfo");

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options, SignedDelivery(options, JsonSerializer.Serialize(payload)));

        AssertRejection(delivery, "发货载荷解析失败");
    }

    [Fact]
    public void VerifyDelivery_MalformedMessage_IsRejectedAsUnparsable()
    {
        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(WeChatMiniGameDeliveryTests.Options(), "not-json");

        AssertRejection(delivery, "消息体解析失败");
    }

    [Theory]
    [InlineData("sandbox", 1)]
    [InlineData("release", 0)]
    public void VerifyDelivery_ValidPayload_ProducesChannelFact(string environment, int payloadEnvironment)
    {
        var options = WeChatMiniGameDeliveryTests.Options(environment);

        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(options,
            SignedDelivery(options, JsonSerializer.Serialize(Payload("PO-FACT", environment: payloadEnvironment))));

        Assert.True(delivery.Success);
        Assert.Null(delivery.Failure);
        Assert.Equal("PO-FACT", delivery.Fact!.OutTradeNo);
        Assert.Equal(12800, delivery.Fact.AmountMinor);
        Assert.Equal("wx-txn-1", delivery.Fact.TransactionId);
        Assert.Equal("100121", delivery.Fact.ProductId);
        Assert.Equal(WeChatMiniGameSignature.PayerDigest(MiniGameApplicationIdentifier, "openid-1"), delivery.Fact.PayerDigest);
        Assert.Equal(environment, delivery.Fact.Environment);
    }

    // ---------- VerifyUrlChallenge ----------

    [Theory]
    [InlineData("not-a-number", "nonce-1", "echo", true, false)]
    [InlineData(Timestamp, "", "echo", true, false)]
    [InlineData(Timestamp, "nonce-1", "", true, false)]
    [InlineData(Timestamp, "nonce-1", "echo", false, false)]
    [InlineData(Timestamp, "nonce-1", "echo", true, true)]
    public void VerifyUrlChallenge_ValidatesParametersAndSignature(string timestamp, string nonce, string echo, bool validSignature, bool expected)
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        // 签名按同一组参数计算：参数不合法时失败只可能来自参数校验，而不是签名。
        var signature = validSignature ? WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, timestamp, nonce, null) : "invalid";

        Assert.Equal(expected, WeChatMiniGameDeliveryPushVerifier.VerifyUrlChallenge(options, timestamp, nonce, echo, signature));
    }

    [Theory]
    [InlineData(256, 1024, true)]
    [InlineData(257, 1024, false)]
    [InlineData(256, 1025, false)]
    public void VerifyUrlChallenge_EnforcesNonceAndEchoLengthLimits(int nonceLength, int echoLength, bool expected)
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        var nonce = new string('n', nonceLength);
        var echo = new string('e', echoLength);
        var signature = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, nonce, null);

        Assert.Equal(expected, WeChatMiniGameDeliveryPushVerifier.VerifyUrlChallenge(options, Timestamp, nonce, echo, signature));
    }

    // ---------- 控制器：验签结果经回调落到微信应答 ----------

    [Fact]
    public async Task DeliveryPush_SafeMode_ThroughCallback_RecordsPaymentFact()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            options.MessagePushEncodingAesKey = NewEncodingAesKey();
            var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false);
            var cipherText = EncryptPushMessage(options.MessagePushEncodingAesKey, MiniGameApplicationIdentifier, push.Body).CipherText;
            var messageSignature = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, push.Timestamp, push.Nonce, cipherText);

            var reply = await NotifyAsync(Controller(db, options), JsonSerializer.Serialize(new { Encrypt = cipherText }),
                "?timestamp=" + push.Timestamp + "&nonce=" + push.Nonce + "&msg_signature=" + messageSignature);

            Assert.Equal(200, reply.Status);
            Assert.Equal(99999, reply.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal("等待游戏服持久回执", reply.Payload.GetProperty("ErrMsg").GetString());
            var refreshed = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.PublicOrderId == order.PublicOrderId);
            Assert.Equal(PurchaseOrderPaymentState.Paid, refreshed.PaymentState);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(PurchaseOrderTransactionResult.Confirmed,
                (await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().SingleAsync()).Result);
        }
    }

    [Fact]
    public async Task DeliveryPush_RepeatedNotification_AcknowledgesWithoutNewFulfillment()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false);
            var query = "?timestamp=" + push.Timestamp + "&nonce=" + push.Nonce + "&signature=" + push.Signature;
            var controller = Controller(db, WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id));

            var first = await NotifyAsync(controller, push.Body, query);
            var repeated = await NotifyAsync(controller, push.Body, query);

            Assert.Equal(99999, first.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal("等待游戏服持久回执", first.Payload.GetProperty("ErrMsg").GetString());
            Assert.Equal(99999, repeated.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal("等待游戏服持久回执", repeated.Payload.GetProperty("ErrMsg").GetString());
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().CountAsync());

            // 游戏服持久回执落地后同一笔通知再次到达：按官方约定回成功，但不再产生新的履约意图。
            await db.MainDb.Updateable<GamePurchaseOrderEntity>().SetColumns(row => row.DeliveryState == PurchaseOrderDeliveryState.Settled)
                .Where(row => row.Id == order.Id).ExecuteCommandAsync();
            var settled = await NotifyAsync(controller, push.Body, query);

            Assert.Equal(200, settled.Status);
            Assert.Equal(0, settled.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal("Success", settled.Payload.GetProperty("ErrMsg").GetString());
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("unsupported-event", "不支持的事件类型")]
    [InlineData("missing-minigame", "缺少 MiniGame 节点")]
    [InlineData("quantity", "道具数量或分区不匹配")]
    [InlineData("zone", "道具数量或分区不匹配")]
    [InlineData("pay-event-signature", "PayEventSig 校验失败")]
    [InlineData("payload-unparsable", "发货载荷解析失败")]
    [InlineData("missing-amount", "发货载荷缺少订单号或金额")]
    public async Task DeliveryPush_UnverifiableDeliveries_ReturnReasonVerbatim_WithoutRecordingPayment(string scenario, string expected)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            var body = UnverifiableDelivery(options, order.PublicOrderId, scenario);
            var signature = WeChatMiniGameSignature.ComputePushSignature(options.MessagePushToken, Timestamp, Nonce, null);

            var reply = await NotifyAsync(Controller(db, options), body, "?timestamp=" + Timestamp + "&nonce=" + Nonce + "&signature=" + signature);

            Assert.Equal(200, reply.Status);
            Assert.Equal(99999, reply.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal(expected, reply.Payload.GetProperty("ErrMsg").GetString());
            Assert.Empty(await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().ToListAsync());
            Assert.Equal(PurchaseOrderPaymentState.PendingPayment,
                (await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.Id == order.Id)).PaymentState);
        }
    }

    [Theory]
    [InlineData("plaintext-signature-tampered", "消息推送签名校验失败")]
    [InlineData("safe-mode-required", "该入口要求安全模式")]
    [InlineData("malformed-json", "消息体解析失败")]
    public async Task DeliveryPush_UnverifiablePushSignatures_ReturnReasonVerbatim(string scenario, string expected)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false);
            var body = push.Body;
            var signature = push.Signature;
            if (scenario == "safe-mode-required") { options.MessagePushEncodingAesKey = NewEncodingAesKey(); }
            if (scenario == "plaintext-signature-tampered") { signature = FlipLastCharacter(signature); }
            if (scenario == "malformed-json") { body = "not-json"; }

            var reply = await NotifyAsync(Controller(db, options), body, "?timestamp=" + push.Timestamp + "&nonce=" + push.Nonce + "&signature=" + signature);

            Assert.Equal(200, reply.Status);
            Assert.Equal(99999, reply.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal(expected, reply.Payload.GetProperty("ErrMsg").GetString());
            Assert.Empty(await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().ToListAsync());
            Assert.Equal(PurchaseOrderPaymentState.PendingPayment,
                (await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.Id == order.Id)).PaymentState);
        }
    }

    private static void AssertRejection(WeChatMiniGameDeliveryVerification delivery, string reason)
    {
        Assert.False(delivery.Success);
        Assert.Equal(reason, delivery.Failure);
        Assert.Null(delivery.Fact);
    }

    /// <summary>按推送签名可通过、但发货校验必然失败的场景生成消息；每种场景对应一个固定失败文案。</summary>
    private static string UnverifiableDelivery(WeChatMiniGameOptions options, string outTradeNo, string scenario)
    {
        switch (scenario)
        {
            case "unsupported-event":
                var mallPayload = JsonSerializer.Serialize(Payload(outTradeNo));
                return DeliveryMessage(MallEvent, mallPayload, WeChatMiniGameSignature.ComputePayEventSig(options.AppKey, MallEvent, mallPayload));
            case "missing-minigame":
                return JsonSerializer.Serialize(new Dictionary<string, object?> { ["Event"] = InGameEvent });
            case "quantity":
                return SignedDelivery(options, JsonSerializer.Serialize(Payload(outTradeNo, quantity: 2)));
            case "zone":
                return SignedDelivery(options, JsonSerializer.Serialize(Payload(outTradeNo, zoneId: "2")));
            case "pay-event-signature":
                return DeliveryMessage(InGameEvent, JsonSerializer.Serialize(Payload(outTradeNo)), "invalid-signature");
            case "payload-unparsable":
                return SignedDelivery(options, "not-json");
            default:
                // missing-amount
                return SignedDelivery(options, JsonSerializer.Serialize(Payload(outTradeNo, actualPrice: 0)));
        }
    }

    private static string SignedDelivery(WeChatMiniGameOptions options, string payload)
    {
        return DeliveryMessage(InGameEvent, payload, WeChatMiniGameSignature.ComputePayEventSig(options.AppKey, InGameEvent, payload));
    }

    private static string DeliveryMessage(string eventName, string payload, string payEventSignature)
    {
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ToUserName"] = "gh_x",
            ["FromUserName"] = "openid-1",
            ["CreateTime"] = 1_800_000_000,
            ["MsgType"] = "event",
            ["Event"] = eventName,
            ["MiniGame"] = new Dictionary<string, object?> { ["Payload"] = payload, ["PayEventSig"] = payEventSignature },
        });
    }

    /// <summary>道具直购发货载荷；默认与 WeChatMiniGameDeliveryTests.Options() 的 sandbox 环境、分区 1 一致。</summary>
    private static Dictionary<string, object?> Payload(string outTradeNo, int quantity = 1, string zoneId = "1", int environment = 1, long actualPrice = 12800)
    {
        return new Dictionary<string, object?>
        {
            ["OpenId"] = "openid-1",
            ["Env"] = environment,
            ["OutTradeNo"] = outTradeNo,
            ["GoodsInfo"] = new Dictionary<string, object?>
            {
                ["ProductId"] = "100121",
                ["Quantity"] = quantity,
                ["ZoneId"] = zoneId,
                ["ActualPrice"] = actualPrice,
            },
            ["WeChatPayInfo"] = new Dictionary<string, object?> { ["TransactionId"] = "wx-txn-1" },
        };
    }

    private static WeChatMiniGameOptions SafeModeOptions()
    {
        var options = WeChatMiniGameDeliveryTests.Options();
        options.MessagePushEncodingAesKey = NewEncodingAesKey();
        return options;
    }

    /// <summary>43 位 Base64 的 EncodingAESKey（解码后 32 字节，字节值 0..31）。</summary>
    private static string NewEncodingAesKey()
    {
        return Convert.ToBase64String(Enumerable.Range(0, 32).Select(index => (byte)index).ToArray());
    }

    /// <summary>按微信安全模式加密：明文为 random(16B) + msg_len(4B, 网络字节序) + msg + 应用标识，AES-256-CBC，整块填充。</summary>
    private static EncryptedPush EncryptPushMessage(string encodingAesKey, string applicationIdentifier, string message)
    {
        var key = Convert.FromBase64String(encodingAesKey.PadRight(encodingAesKey.Length + ((4 - encodingAesKey.Length % 4) % 4), '='));
        var random = new byte[16];
        RandomNumberGenerator.Fill(random);
        var length = BitConverter.GetBytes(message.Length);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(length);
        }

        var plain = random.Concat(length).Concat(Encoding.UTF8.GetBytes(message)).Concat(Encoding.UTF8.GetBytes(applicationIdentifier)).ToArray();
        var padding = (byte)(32 - plain.Length % 32);
        plain = plain.Concat(Enumerable.Repeat(padding, padding)).ToArray();
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            aes.Mode = CipherMode.CBC;
            aes.IV = key[..16];
            aes.Padding = PaddingMode.None;
            using (var encryptor = aes.CreateEncryptor())
            {
                return new EncryptedPush(Convert.ToBase64String(encryptor.TransformFinalBlock(plain, 0, plain.Length)));
            }
        }
    }

    private static string FlipLastCharacter(string value)
    {
        return value[..^1] + (value.EndsWith("0", StringComparison.Ordinal) ? "1" : "0");
    }

    private static GamePurchaseOrderWeChatMiniGameController Controller(ClientApiTestDb db, WeChatMiniGameOptions options)
    {
        return new GamePurchaseOrderWeChatMiniGameController(db.Repository<GameUserEntity>(), new StubIdentityClient(),
            new WeChatMiniGameDeliveryTests.StubOptionsProvider(options), new WeChatMiniGameDeliveryTests.StubSessionStore("session-key", "openid-1"),
            new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60), db.MainDb),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), new PurchaseOrderPaymentService(db.MainDb, TimeProvider.System));
    }

    private static async Task<Reply> NotifyAsync(GamePurchaseOrderWeChatMiniGameController controller, string body, string query)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = "POST";
        httpContext.Request.Path = "/api/GamePurchaseOrderWeChatMiniGame/NotifyGoodsDelivery/7001";
        httpContext.Request.RouteValues["packageId"] = "7001";
        httpContext.Request.QueryString = new QueryString(query);
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        httpContext.Response.Body = new MemoryStream();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var content = Assert.IsType<ContentResult>(await controller.NotifyGoodsDelivery());
        using (var document = JsonDocument.Parse(content.Content ?? "{}"))
        {
            return new Reply(content.StatusCode ?? 0, document.RootElement.Clone());
        }
    }

    private sealed record EncryptedPush(string CipherText);

    private sealed record Reply(int Status, JsonElement Payload);

    private sealed class StubIdentityClient : IWeChatMiniGameIdentityClient
    {
        public Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
        {
            return Task.FromResult(new WeChatMiniGameIdentityResult { Success = true, OpenId = "openid-1", SessionKey = "session-key" });
        }
    }
}
