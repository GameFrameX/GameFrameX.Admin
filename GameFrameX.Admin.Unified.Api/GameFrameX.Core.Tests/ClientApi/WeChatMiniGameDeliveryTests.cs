using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using Serilog;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 微信小游戏道具直购的离线测试：载荷按官方字段与公式生成；发货推送按官方签名与 PayEventSig 验真后才把支付事实落库。
/// 全部用例不触达微信线上接口，渠道凭证由夹具注入。
/// </summary>
public sealed class WeChatMiniGameDeliveryTests
{
    private const long ApplicationId = 75872359547904;
    private const string AppKey = "midas-app-key";
    private const string AppSecret = "midas-app-secret";
    private const string OfferId = "offer-2-0";
    private const string ZoneId = "1";
    private const string PushToken = "AAAAA";

    internal static WeChatMiniGameOptions Options(string environment = "sandbox", long applicationId = ApplicationId)
    {
        return new WeChatMiniGameOptions
        {
            ApplicationId = applicationId,
            PackageId = CommerceTestContext.PackageId,
            EffectivePackageId = CommerceTestContext.PackageId,
            VersionId = environment == "sandbox" ? 801 : 802,
            Environment = environment,
            AppId = "wxba5fad812f8e6fb9",
            AppSecret = AppSecret,
            OfferId = OfferId,
            ZoneId = ZoneId,
            AppKey = AppKey,
            Platform = "android",
            MessagePushToken = PushToken
        };
    }

    [Fact]
    public async Task PayloadProvider_BuildsDocumentShapedSignData_AndBothSignatures()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var options = Options(applicationId: db.TestApplication.Id);
            var provider = new WeChatMiniGamePaymentPayloadProvider(new StubOptionsProvider(options), new StubSessionStore("session-key", "openid-1"), new GamePlayerOrderChannelBinding(db.MainDb));
            var order = await CreateOrderAsync(db);
            var payload = await provider.CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None);

            Assert.NotNull(payload);
            var value = payload!.Value;
            Assert.Equal("wechatminigame", value.GetProperty("channel").GetString());
            var signData = value.GetProperty("signData").GetString()!;
            Assert.Contains("\"mode\":\"goods\"", signData);
            Assert.Contains("\"offerId\":\"" + OfferId + "\"", signData);
            Assert.Contains("\"zoneId\":\"" + ZoneId + "\"", signData);
            Assert.Contains("\"env\":1", signData);
            Assert.Contains("\"goodsPrice\":12800", signData);
            Assert.Contains("\"outTradeNo\":\"" + order.OrderId + "\"", signData);
            Assert.Equal(WeChatMiniGameSignature.ComputeClientPaySig(AppKey, signData), value.GetProperty("paySig").GetString());
            Assert.Equal(WeChatMiniGameSignature.ComputeClientSignature("session-key", signData), value.GetProperty("signature").GetString());
        }
    }

    [Fact]
    public async Task PayloadProvider_WithoutSessionOrOptions_ReturnsUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            var order = NewOrder();
            var withoutSession = new WeChatMiniGamePaymentPayloadProvider(new StubOptionsProvider(Options()), new StubSessionStore(null, null), new GamePlayerOrderChannelBinding(db.MainDb));
            var withoutOptions = new WeChatMiniGamePaymentPayloadProvider(new StubOptionsProvider(null), new StubSessionStore("session-key", "openid-1"), new GamePlayerOrderChannelBinding(db.MainDb));

            Assert.Null(await withoutSession.CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None));
            Assert.Null(await withoutOptions.CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeliveryPush_VerifiedSignature_RecordsPaymentFact_AndWaitsForDurableGrant(bool expired)
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await CreateOrderAsync(db);
            var (body, timestamp, nonce, signature) = BuildDeliveryPush(order, false, false);

            if (expired)
            {
                await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.ExpiresAt == 1)
                    .Where(row => row.Id == order.Id).ExecuteCommandAsync();
                var handler = new ClientApiRecordingHttpHandler();
                var expiry = new ChannelPaymentExpiry(db.MainDb, new ClientApiTestHttpClientFactory(handler), null!);
                await expiry.RunAsync(2, default);
                Assert.Empty(handler.RequestUris);
                Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.Voided, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id)).Status);
            }

            var (status, payload) = await NotifyAsync(db, body, timestamp, nonce, signature);

            Assert.Equal(200, status);
            Assert.Equal(200, (await NotifyAsync(db, body, timestamp, nonce, signature)).Status);
            Assert.Equal(99999, payload.GetProperty("ErrCode").GetInt32());
            var refreshed = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.OrderId == order.OrderId);
            Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.NotShipped, refreshed.Status);
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(ChannelTransactionResult.Confirmed,
                (await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().SingleAsync()).Result);
            var recorded = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
            Assert.Null(recorded.PaidAt);
        }
    }

    [Fact]
    public async Task DeliveryPush_TamperedSignatureOrEventSig_IsRejected_WithoutPaymentFact()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await CreateOrderAsync(db);
            var (body, timestamp, nonce, signature) = BuildDeliveryPush(order, false, true);

            var (status, payload) = await NotifyAsync(db, body, timestamp, nonce, signature);

            Assert.Equal(200, status);
            Assert.Equal(99999, payload.GetProperty("ErrCode").GetInt32());
            var refreshed = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.OrderId == order.OrderId);
            Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.Unpaid, refreshed.Status);
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PaymentDecision_UnknownOrders_AreSearchableByDigestOnly()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await CreateOrderAsync(db);
            var file = Path.Combine(AppContext.BaseDirectory, $"delivery-{Guid.NewGuid():N}.log");
            string[] ids = { "PO261217UNKNOWN00000000000001", "PO261217UNKNOWN00000000000002" };
            try
            {
                using (var sink = new LoggerConfiguration().MinimumLevel.Warning().WriteTo.File(file).CreateLogger())
                {
                    using (var factory = LoggerFactory.Create(builder => builder.AddSerilog(sink)))
                    {
                        var logger = factory.CreateLogger<GamePlayerOrderController>();
                        foreach (var id in ids.Append(ids[0]))
                        {
                            var push = BuildDeliveryPush(order, false, false, id);
                            var (status, payload) = await NotifyAsync(db, push.Body, push.Timestamp, push.Nonce, push.Signature, logger);
                            Assert.Equal(200, status);
                            Assert.Equal(99999, payload.GetProperty("ErrCode").GetInt32());
                        }
                    }
                }

                var lines = File.ReadAllLines(file);
                Assert.Equal(3, lines.Length);
                foreach (var id in ids)
                {
                    var digest = Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)));
                    Assert.Equal(id == ids[0] ? 2 : 1, lines.Count(line => line.Contains(digest, StringComparison.Ordinal)));
                    Assert.DoesNotContain(lines, line => line.Contains(id, StringComparison.Ordinal));
                }

                Assert.Empty(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
                Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
            }
            finally
            {
                File.Delete(file);
            }
        }
    }

    [Fact]
    public async Task DeliveryPush_UnknownOrder_RejectsWithoutChoosingEnvironment_AndAsksWeChatToRetry()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await CreateOrderAsync(db);
            var (body, timestamp, nonce, signature) = BuildDeliveryPush(order, false, false, "PO261217UNKNOWN00000000000001");

            var logger = new WeChatPurchaseSessionTests.BindingLogger();
            var (status, payload) = await NotifyAsync(db, body, timestamp, nonce, signature, logger);

            Assert.Contains(logger.Warnings, warning => warning.Contains("无法绑定原单")
                                                        && warning.Contains(db.TestApplication.Id.ToString(CultureInfo.InvariantCulture))
                                                        && warning.Contains(CommerceTestContext.PackageId.ToString(CultureInfo.InvariantCulture)));

            Assert.Equal(99999, payload.GetProperty("ErrCode").GetInt32());
            // 无法定位原单时没有可信环境，禁止写入带环境的支付交易记录。
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().CountAsync());
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("other", "100121", "wx-txn-1", 1, false)]
    [InlineData("openid-1", "100122", "wx-txn-1", 1, false)]
    [InlineData("openid-1", "100121", "", 1, false)]
    [InlineData("openid-1", "100121", "wx-txn-1", 0, false)]
    [InlineData("openid-1", "100121", "wx-txn-1", 1, true)]
    public async Task Delivery_RejectsUnboundEvidence(string payer, string product, string transaction, int env, bool wrongEventSignature)
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await CreateOrderAsync(db);
            var push = BuildDeliveryPush(order, wrongEventSignature, false, payer: payer, productId: product, transactionId: transaction, environment: env);
            var result = await NotifyAsync(db, push.Body, push.Timestamp, push.Nonce, push.Signature);
            Assert.Equal(99999, result.Payload.GetProperty("ErrCode").GetInt32());
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.Unpaid, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync()).Status);
        }
    }

    internal static async Task<GamePlayerOrderEntity> CreateOrderAsync(ClientApiTestDb db)
    {
        db.SeedPackage(7001, "minigame-fixture");
        db.InitBusinessTables(typeof(GamePlayerOrderFulfillmentEntity), typeof(GamePlayerOrderChannelTransactionEntity));
        var provider = new WeChatMiniGamePaymentPayloadProvider(new StubOptionsProvider(Options(applicationId: db.TestApplication.Id)),
            new StubSessionStore("session-key", "openid-1"), new GamePlayerOrderChannelBinding(db.MainDb));
        var controller = GamePlayerOrderTestContext.CreateController(db, new[] { provider });
        var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
            GamePlayerOrderTestContext.Create(db.TestApplication.Id))));
        return await db.MainDb.Queryable<GamePlayerOrderEntity>()
            .SingleAsync(row => row.OrderId == data.GetProperty("OrderId").GetString());
    }

    internal static GamePlayerOrderEntity NewOrder()
    {
        return new GamePlayerOrderEntity
        {
            Id = 1,
            ApplicationId = ApplicationId,
            SourcePackageId = CommerceTestContext.PackageId,
            EffectivePackageId = CommerceTestContext.PackageId,
            PaymentConfigVersionId = 801,
            ChannelConfigRevision = 801,
            Environment = "sandbox",
            IsDirectPurchase = true,
            AccountId = "1001",
            PlayerId = "3001",
            AreaId = 2001,
            OrderId = "PO261217TEST00000000000000001",
            Status = Entity.Enum.GamePlayerOrderStatusEnum.Unpaid,
            ProductId = "100121",
            OfferKey = "offer_AdvancedBattlePass",
            PayChannel = "wechatminigame", Channel = "", Platform = "", AdventureSuffix = "",
            Amount = 12800,
            Currency = "CNY"
        };
    }

    internal sealed record Push(string Body, string Timestamp, string Nonce, string Signature);

    internal sealed record Reply(int Status, JsonElement Payload);

    internal static Push BuildDeliveryPush(GamePlayerOrderEntity order,
        bool tamperEventSig, bool tamperPushSignature, string? outTradeNo = null, long actualPrice = 12800, string payer = "openid-1", string? productId = null, string transactionId = "wx-txn-1", int environment = 1)
    {
        var payload = JsonSerializer.Serialize(new
        {
            OpenId = payer,
            Env = environment,
            OutTradeNo = outTradeNo ?? order.OrderId,
            GoodsInfo = new
            {
                ProductId = productId ?? order.ProductId,
                Quantity = 1,
                ZoneId = ZoneId,
                OrigPrice = actualPrice,
                ActualPrice = actualPrice,
                Attach = string.Empty,
                OrderSource = 1
            },
            WeChatPayInfo = new
            {
                MchOrderNo = "mch-1",
                TransactionId = transactionId
            }
        });
        var eventName = "minigame_game_pay_goods_deliver_notify";
        var payEventSig = WeChatMiniGameSignature.ComputePayEventSig(AppKey, eventName, payload);
        if (tamperEventSig)
        {
            payEventSig = payEventSig.Substring(0, payEventSig.Length - 1) + (payEventSig.EndsWith("0", StringComparison.Ordinal) ? "1" : "0");
        }

        var body = JsonSerializer.Serialize(new
        {
            ToUserName = "gh_x",
            FromUserName = "openid-1",
            CreateTime = 1_800_000_000,
            MsgType = "event",
            Event = eventName,
            MiniGame = new { Payload = payload, PayEventSig = payEventSig }
        });
        var timestamp = "1800000000";
        var nonce = "nonce-1";
        var signature = WeChatMiniGameSignature.ComputePushSignature(PushToken, timestamp, nonce, null);
        if (tamperPushSignature)
        {
            signature = signature.Substring(0, signature.Length - 1) + (signature.EndsWith("0", StringComparison.Ordinal) ? "1" : "0");
        }

        return new Push(body, timestamp, nonce, signature);
    }

    internal static async Task<Reply> NotifyAsync(ClientApiTestDb db, string body, string timestamp, string nonce, string signature,
        ILogger<GamePlayerOrderController>? logger = null)
    {
        var controller = CallbackController(db, logger);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = "POST";
        httpContext.Request.Path = "/api/GamePlayerOrderWeChatMiniGame/NotifyGoodsDelivery/7001";
        httpContext.Request.RouteValues["packageId"] = "7001";
        httpContext.Request.QueryString = new QueryString("?timestamp=" + timestamp + "&nonce=" + nonce + "&signature=" + signature);
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        httpContext.Response.Body = new MemoryStream();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var result = await controller.NotifyGoodsDelivery();
        var content = Assert.IsType<ContentResult>(result);
        using (var document = JsonDocument.Parse(content.Content ?? "{}"))
        {
            return new Reply(httpContext.Response.StatusCode, document.RootElement.Clone());
        }
    }

    internal static GamePlayerOrderController CallbackController(ClientApiTestDb db,
        ILogger<GamePlayerOrderController>? logger = null, WeChatMiniGameOptions? options = null, HttpMessageHandler? gameServer = null)
    {
        // 回调内联投递与后台循环共用同一账本与投递器；游戏服应答由同一个 HTTP 处理器提供。
        var handler = gameServer ?? new ClientApiRecordingHttpHandler();
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), TimeProvider.System, intents);
        return new GamePlayerOrderController(db.Repository<GamePlayerOrderEntity>(), db.Repository<GamePlayerEntity>(), new HttpClient(handler, false), dispatcher,
            new GamePlayerOrderRefundService(db.MainDb, intents, dispatcher, TimeProvider.System), null!, null!, null!, Array.Empty<GameFrameX.Payment.Abstract.IPurchasePaymentPayloadProvider>(),
            Microsoft.Extensions.Options.Options.Create(new GamePlayerOrderOptions()), TimeProvider.System, new ClientApiTestHttpClientFactory(handler),
            new StubOptionsProvider(options ?? Options(applicationId: db.TestApplication.Id)),
            new GamePlayerOrderPaymentService(db.MainDb, TimeProvider.System), logger);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UrlChallenge_OnlyEchoesVerifiedProvider(bool valid)
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.SeedPackage(7001, "minigame-fixture");
            var controller = CallbackController(db);
            var http = new DefaultHttpContext();
            http.Request.RouteValues["packageId"] = "7001";
            var signature = WeChatMiniGameSignature.ComputePushSignature(Options().MessagePushToken, "1711111111", "fixture-nonce", null);
            http.Request.QueryString = new QueryString("?timestamp=1711111111&nonce=fixture-nonce&echostr=fixture-echo&signature=" + (valid ? signature : "invalid"));
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            var result = await controller.NotifyGoodsDelivery(7001);
            if (valid)
            {
                Assert.Equal("fixture-echo", Assert.IsType<ContentResult>(result).Content);
            }
            else
            {
                Assert.Equal(403, Assert.IsType<StatusCodeResult>(result).StatusCode);
            }

            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
        }
    }

    internal sealed class StubOptionsProvider : IWeChatMiniGameOptionsProvider
    {
        private readonly WeChatMiniGameOptions _options;

        public StubOptionsProvider(WeChatMiniGameOptions options)
        {
            _options = options;
        }

        public WeChatMiniGameOptions? Find(long applicationId, string environment)
        {
            return _options != null && _options.ApplicationId == applicationId && _options.Environment == environment ? _options : null;
        }

        public WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId)
        {
            return _options?.PackageId == packageId ? FindByApplication(applicationId) : null;
        }

        public WeChatMiniGameOptions? FindPayment(long applicationId, long packageId, string environment)
        {
            return FindForPackage(applicationId, packageId)?.Environment == environment ? _options : null;
        }

        public WeChatMiniGameOptions? FindBound(long applicationId, long source, long effective, string environment, long? versionId)
        {
            return FindPayment(applicationId, source, environment)?.VersionId == versionId ? _options : null;
        }

        public WeChatMiniGameOptions? FindByApplication(long applicationId)
        {
            return _options != null && _options.ApplicationId == applicationId ? _options : null;
        }
    }

    internal sealed class StubSessionStore : IWeChatMiniGameSessionStore
    {
        private readonly string? _sessionKey;
        private readonly string? _openId;

        public StubSessionStore(string? sessionKey, string? openId)
        {
            _sessionKey = sessionKey;
            _openId = openId;
        }

        public Task<WeChatMiniGameSession?> FindLatestAsync(long applicationId, long packageId, string wechatApplicationId, long userId, CancellationToken cancellationToken)
        {
            return Task.FromResult(_sessionKey == null ? null : new WeChatMiniGameSession { OpenId = _openId ?? string.Empty, SessionKey = _sessionKey });
        }

        public Task SaveAsync(long applicationId, long packageId, string wechatApplicationId, long userId, string openId, string sessionKey, string unionId, long expiresAt,
            CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class StubIdentityClient : IWeChatMiniGameIdentityClient
    {
        public Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
        {
            return Task.FromResult(new WeChatMiniGameIdentityResult { Success = true, OpenId = "openid-1", SessionKey = "session-key" });
        }
    }
}