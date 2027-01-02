using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Core.Service.Business;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services.PublicCallback;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using GameFrameX.Client.Api.Services.PayVerification;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Google;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.AliPay;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.Option;
using GameFrameX.Payment.Google.Option;
using GameFrameX.Payment.Xsolla.Option;
using Google.Apis.AndroidPublisher.v3.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiPaymentCallbackEndpointTests
{
    [Theory]
    [InlineData("apple", true)]
    [InlineData("xsolla", true)]
    [InlineData("alipay", false)]
    public async Task RegisteredEndpoint_UsesOriginalEffectivePackage(string channel, bool endpoint)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, channel);
            SeedInheritingChild(db, 6004);
            db.SeedPackage(6002, "payments.other");
            var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
            order.SourcePackageId = 6004;
            order.EffectivePackageId = 6001;
            order.PaymentConfigVersionId = endpoint ? await RegisterEndpointAsync(db, channel) : 301;
            Assert.Equal(endpoint, await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6002), order));
            Assert.Equal(6004, order.SourcePackageId);
        }
    }

    [Fact]
    public async Task CallbackCandidates_OnlyCurrentAndLiveOriginalOrders_RejectAmbiguousMerchants()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "alipay");
            db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
            var app = db.TestApplication.Id;
            var config = new GamePaymentConfigEntity
            {
                Id = 301, ApplicationId = app, PackageId = 6001,
                PayChannel = "alipay", IsEnabled = true, IsDeleted = false, ConfigJson = "{}", Remark = ""
            };
            foreach (var merchant in new[] { "first", "unused", "current" })
            {
                var json = JsonSerializer.Serialize(new AliPayOptionSetting(merchant));
                config.ConfigJson = json;
                var transaction = await db.MainDb.Ado.UseTranAsync(async () =>
                {
                    if (config.CurrentVersionId == null)
                    {
                        await db.MainDb.Insertable(config).ExecuteCommandAsync();
                    }

                    await PaymentVersions.PublishAsync(db.MainDb, config, json);
                });
                Assert.True(transaction.IsSuccess, transaction.ErrorMessage);
                if (merchant == "first")
                {
                    await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => new GamePlayerOrderEntity
                            { PaymentConfigVersionId = config.CurrentVersionId, ExpiresAt = 4102444800, IsSandbox = false })
                        .Where(o => o.Id == 7001).ExecuteCommandAsync();
                }
            }

            var context = db.CreateHttpContext(6001);
            context.Request.RouteValues["appId"] = app;
            var provider = new PaymentOptionSettingProvider(db.MainDb, new HttpContextAccessor { HttpContext = context });
            var options = provider.GetOptionSettings<AliPayOptionSetting>("alipay").ToList();
            Assert.Equal(new[] { "current", "first" }, options.Select(x => x.GetApplicationIdentifier()));
            var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
            Assert.Null(CallbackVersions.Accept(context, options));
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, context, order));
            Assert.NotNull(CallbackVersions.Accept(context, options.Where(x => x.GetApplicationIdentifier() == "first")));
            Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, context, order));
            await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => o.ExpiresAt == 1).Where(o => o.Id == 7001).ExecuteCommandAsync();
            Assert.Single(provider.GetOptionSettings("alipay"));
            await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => o.Status == GamePlayerOrderStatusEnum.Shipped).Where(o => o.Id == 7001).ExecuteCommandAsync();
            Assert.Equal(2, provider.GetOptionSettings("alipay").Count());
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyAliPay_ValidSignatureShipsOrderOnce()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "alipay");
            using (var rsa = RSA.Create(2048))
            {
                var factory = CallbackPaymentFactory.WithAliPay(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()));
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, factory);
                AttachQuery(controller, db, CreateAliPayNotify(7001, "6.50", rsa));

                var result = await controller.NotifyAliPay();

                var root = ClientApiResultReader.Read(result);
                var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7001);
                var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
                Assert.Equal(0, ClientApiResultReader.Code(root));
                Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
                Assert.Equal(650, player.AllRecharge);
                Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
            }
        }
    }

    [Fact]
    public async Task AliPay_HttpSignedCallback_ReplaysOnce_AndForeignPackageCannotReplay()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "alipay");
            db.SeedApplication(8_000_000_002, "http-payment-other");
            db.SeedPackage(6002, "http.payment.other", 8_000_000_002);
            using (var rsa = RSA.Create(2048))
            {
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, CallbackPaymentFactory.WithAliPay(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
                using (var host = await new HostBuilder().ConfigureWebHost(web =>
                       {
                           web.UseTestServer();
                           web.ConfigureServices(services =>
                           {
                               services.AddSingleton<global::SqlSugar.ISqlSugarClient>(db.MainDb);
                               services.AddSingleton<PublicCallbackRouteResolver>();
                               services.AddSingleton(controller);
                               services.AddControllers(options => options.Filters.Add<GameFrameX.Client.Api.Filter.ClientRequestTraceFilter>(int.MinValue)).AddApplicationPart(typeof(GamePlayerOrderController).Assembly).AddControllersAsServices();
                           });
                           web.Configure(app =>
                           {
                               app.UseRouting();
                               app.UseMiddleware<ClientRequestTraceMiddleware>();
                               app.UseMiddleware<PublicCallbackResolutionMiddleware>();
                               app.UseEndpoints(endpoints => endpoints.MapControllers());
                           });
                       }).StartAsync())
                {
                    using (var client = host.GetTestClient())
                    {
                        foreach (var action in new[] { "NotifyAliPay", "NotifyApple", "NotifyGoogle", "NotifyWeChatPay", "NotifyXsolla", "NotifyGoodsDelivery", "NotifyWebShop" })
                        {
                            foreach (var url in new[]
                                     {
                                         $"/6001/{action}", $"/api/GameOrder/{action}/6001", $"/api/GamePlayerOrder/{action}/6001", $"/api/v1/GameOrder/{action}/6001",
                                         $"/api/{db.TestApplication.Id}/6001/{action}", $"/v1/{db.TestApplication.Id}/6001/{action}", $"/{action}/6001"
                                     })
                            {
                                using (var rejected = await client.PostAsync(url, null))
                                {
                                    Assert.Equal(404, (int)rejected.StatusCode);
                                    if (action is "NotifyGoodsDelivery" or "NotifyWebShop")
                                    {
                                        using (var get = await client.GetAsync(url))
                                        {
                                            Assert.Equal(404, (int)get.StatusCode);
                                        }
                                    }
                                }
                            }
                        }

                        var query = QueryString.Create(CreateAliPayNotify(7001, "6.50", rsa).Select(x => new KeyValuePair<string, string?>(x.Key, x.Value)));

                        async Task<int> Notify(long packageId)
                        {
                            using (var response = await client.PostAsync("/" + db.TestApplication.Id + "/" + packageId + "/NotifyAliPay" + query, null))
                            {
                                if (packageId == 6002)
                                {
                                    Assert.Equal(404, (int)response.StatusCode);
                                    return 404;
                                }

                                Assert.Equal(200, (int)response.StatusCode);
                                using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                                {
                                    return ClientApiResultReader.Code(document.RootElement);
                                }
                            }
                        }

                        Assert.NotEqual(0, await Notify(6002));
                        Assert.Empty(handler.RequestPaths);
                        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                        Assert.Equal(0, await Notify(6001));
                        Assert.Equal(0, await Notify(6001));
                        Assert.NotEqual(0, await Notify(6002));
                        Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
                        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                        Assert.Equal(650, db.MainDb.Queryable<GamePlayerEntity>().Single().AllRecharge);
                    }
                }
            }
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyAliPay_RejectsInvalidSignature()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "alipay");
            using (var rsa = RSA.Create(2048))
            {
                var query = CreateAliPayNotify(7001, "6.50", rsa);
                using (var wrongRsa = RSA.Create(2048))
                {
                    query["sign"] = SignAliPay(query, wrongRsa);
                    var controller = CreateController(db, CallbackGameServerHandler.Create(), CallbackPaymentFactory.WithAliPay(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
                    AttachQuery(controller, db, query);

                    var result = await controller.NotifyAliPay();

                    var root = ClientApiResultReader.Read(result);
                    var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7001);
                    Assert.Equal((int)AuthErrorCode.SignatureVerifyFailed, ClientApiResultReader.Code(root));
                    Assert.Equal("签名验证失败", ClientApiResultReader.Message(root));
                    Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                }
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GamePlayerOrder_NotifyXsolla_OwnPackageShips_ForeignPackageRejected(bool foreignPackage)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "xsolla", "9007001");
            var secret = "xsolla-secret";
            var body = JsonSerializer.Serialize(new
            {
                notification_type = "order_paid",
                transaction = new { external_id = "7001" },
                order = new { id = 9007001, mode = "default", amount = "6.50", currency = "USD" },
                user = new { external_id = "3001" }
            });
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler, CallbackPaymentFactory.WithXsolla(secret));
            AttachBody(controller, db, body);
            controller.Request.Headers.Authorization = "Signature " + Sha1Hex($"{body}{secret}", Encoding.ASCII);
            if (foreignPackage)
            {
                CommerceTestContext.UseForeignPackage(controller, db);
            }

            var result = await controller.NotifyXsolla();

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7001);
            if (foreignPackage)
            {
                Assert.NotEqual(0, ClientApiResultReader.Code(root));
                Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                Assert.Empty(handler.RequestPaths);
                return;
            }

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal("9007001", order.ProviderTransactionId);
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyXsolla_RejectsMissingSignature()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "xsolla", "9007001");
            var body = JsonSerializer.Serialize(new { notification_type = "order_paid" });
            var controller = CreateController(db, CallbackGameServerHandler.Create(), CallbackPaymentFactory.WithXsolla("secret"));
            AttachBody(controller, db, body);

            var result = await controller.NotifyXsolla();

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(400, controller.Response.StatusCode);
            Assert.NotEqual(0, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GamePlayerOrder_NotifyGoogle_OwnPackageShips_ForeignPackageRejected(bool foreignPackage)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "google");
            var body = CreateGoogleOneTimeProductPushBody();
            var handler = CallbackGameServerHandler.Create();
            var purchaseService = new TestGooglePlayPurchaseService(new GooglePlayPurchaseVerificationResponse
            {
                Setting = new GooglePaymentOptionSetting(),
                PaidAmount = 6.50m, Currency = "CNY",
                Purchase = new ProductPurchase
                {
                    OrderId = "google-provider-order-1",
                    ObfuscatedExternalAccountId = "7001",
                    PurchaseState = 0,
                    PurchaseType = 1,
                    AcknowledgementState = 1
                }
            });
            var controller = CreateController(
                db,
                handler,
                CallbackPaymentFactory.WithGoogle(),
                new TestGooglePubSubPushAuthenticator(true),
                purchaseService);
            AttachBody(controller, db, body);
            controller.Request.Headers.Authorization = "Bearer valid";
            if (foreignPackage)
            {
                CommerceTestContext.UseForeignPackage(controller, db);
            }

            var result = await controller.NotifyGoogle();

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7001);
            if (foreignPackage)
            {
                Assert.NotEqual(0, ClientApiResultReader.Code(root));
                Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                Assert.Empty(handler.RequestPaths);
                return;
            }

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal("google-provider-order-1", order.ProviderTransactionId);
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyGoogle_RejectsInvalidPushJwt()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "google");
            var controller = CreateController(
                db,
                CallbackGameServerHandler.Create(),
                CallbackPaymentFactory.WithGoogle(),
                new TestGooglePubSubPushAuthenticator(false));
            AttachBody(controller, db, CreateGoogleOneTimeProductPushBody());

            var result = await controller.NotifyGoogle();

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(401, controller.Response.StatusCode);
            Assert.NotEqual(0, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GamePlayerOrder_NotifyApple_OwnPackageShips_ForeignPackageRejected(bool foreignPackage)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "apple");
            using (var appleMaterial = AppleJwsTestMaterial.Create())
            {
                var appAccountToken = LongToGuidExact(7001).ToString();
                var transactionJws = appleMaterial.Sign(new JWSTransactionDecodedPayload
                {
                    Price = 6500, Currency = "CNY",
                    TransactionId = "apple-transaction-1",
                    BundleId = "com.gameframex.c108",
                    OriginalTransactionId = "apple-original-1",
                    AppAccountToken = appAccountToken,
                    ProductId = "9001",
                    Environment = ApplePayEnvironment.Production
                });
                var signedPayload = appleMaterial.Sign(new ResponseBodyV2DecodedPayload
                {
                    NotificationType = NotificationTypeV2.ONE_TIME_CHARGE,
                    NotificationUUID = "c108-apple-notification",
                    Version = "2.0",
                    Data = new Data
                    {
                        BundleId = "com.gameframex.c108",
                        Environment = ApplePayEnvironment.Production,
                        SignedTransactionInfo = transactionJws
                    }
                });
                var body = JsonHelper.Serialize(new ResponseBodyV2 { SignedPayload = signedPayload });
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, CallbackPaymentFactory.WithApple(appleMaterial.RootCertificatePem));
                AttachBody(controller, db, body);
                if (foreignPackage)
                {
                    CommerceTestContext.UseForeignPackage(controller, db);
                }

                var result = await controller.NotifyApple();

                var root = ClientApiResultReader.Read(result);
                var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7001);
                if (foreignPackage)
                {
                    Assert.NotEqual(0, ClientApiResultReader.Code(root));
                    Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                    Assert.Empty(handler.RequestPaths);
                    return;
                }

                Assert.Equal(0, ClientApiResultReader.Code(root));
                Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
                Assert.Equal("apple-transaction-1", order.AppleTransactionId);
            }
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyApple_RejectsInvalidBody()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var controller = CreateController(db, CallbackGameServerHandler.Create(), CallbackPaymentFactory.WithApple("invalid-root"));
            AttachBody(controller, db, "{}");

            var result = await controller.NotifyApple();

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(400, controller.Response.StatusCode);
            Assert.NotEqual(0, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData(GamePlayerOrderStatusEnum.Unpaid)]
    [InlineData(GamePlayerOrderStatusEnum.Shipped)]
    [InlineData(GamePlayerOrderStatusEnum.Refunded)]
    public async Task AliPay_ValidSignatureForForeignPackage_CannotClaimOrReplayOrder(GamePlayerOrderStatusEnum status)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "alipay");
            db.SeedApplication(8_000_000_002, "payment-other");
            db.SeedPackage(6002, "payments.other", 8_000_000_002);
            db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(x => x.Status == status).Where(x => x.Id == 7001).ExecuteCommand();
            using (var rsa = RSA.Create(2048))
            {
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, CallbackPaymentFactory.WithAliPay(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
                AttachQuery(controller, db, CreateAliPayNotify(7001, "6.50", rsa));
                controller.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = 6002L;
                var result = await controller.NotifyAliPay();
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
                Assert.Equal(status, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                Assert.Empty(handler.RequestPaths);
                Assert.Equal(0, db.MainDb.Queryable<GamePlayerEntity>().Single().AllRecharge);
            }
        }
    }

    private static GamePlayerOrderController CreateController(
        ClientApiTestDb db,
        HttpMessageHandler handler,
        IPaymentChannelFactory factory,
        IGooglePubSubPushAuthenticator? authenticator = null,
        IGooglePlayPurchaseService? googlePurchaseService = null)
    {
        db.InitBusinessTables(typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderFulfillmentEntity), typeof(GamePlayerOrderChannelTransactionEntity));
#pragma warning disable CS8625 // 测试桩：默认未配置 Google 购买验证服务，模拟 null 结果
        // 回调内联发货与后台循环共用同一套账本与投递器；游戏服应答由同一个 HTTP 处理器提供。
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), TimeProvider.System, intents);
        return new GamePlayerOrderController(
            db.Repository<GamePlayerOrderEntity>(),
            db.Repository<GamePlayerEntity>(),
            new HttpClient(handler, false),
            dispatcher,
            new GamePlayerOrderRefundService(db.MainDb, intents, dispatcher, TimeProvider.System),
            factory,
            authenticator ?? new TestGooglePubSubPushAuthenticator(false),
            googlePurchaseService ?? new TestGooglePlayPurchaseService(null),
            Array.Empty<IPurchasePaymentPayloadProvider>(), Microsoft.Extensions.Options.Options.Create(new GamePlayerOrderOptions()),
            TimeProvider.System, new ClientApiTestHttpClientFactory(handler), new GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame.DatabaseMiniGameOptions(db.MainDb),
            new GamePlayerOrderPaymentService(db.MainDb, TimeProvider.System));
#pragma warning restore CS8625
    }

    private static void SeedOrderGraph(ClientApiTestDb db, long orderId, string payChannel, string? providerOrderId = null)
    {
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedPlayer(3001, 1001, 2001);
        db.SeedPackage(6001, "payments.fixture");
        db.SeedOrder(orderId, 3001, 2001, payChannel, GamePlayerOrderStatusEnum.Unpaid, 650, "9001", providerOrderId, orderId.ToString());
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(x => new GamePlayerOrderEntity { AccountId = "1001", SourcePackageId = 6001, EffectivePackageId = 6001 }).Where(x => x.Id == orderId).ExecuteCommand();
    }

    private static void AttachQuery(GamePlayerOrderController controller, ClientApiTestDb db, Dictionary<string, string> query)
    {
        var context = db.CreateHttpContext(6001);
        context.Response.Body = new MemoryStream();
#pragma warning disable CS8620 // 测试输入 Dictionary<string,string> 与 QueryString.Create 期望的 string? 仅可空性差异，运行时等价
        context.Request.QueryString = QueryString.Create(query);
#pragma warning restore CS8620
        controller.ControllerContext = new ControllerContext { HttpContext = context };
    }

    private static void AttachBody(GamePlayerOrderController controller, ClientApiTestDb db, string body)
    {
        var context = db.CreateHttpContext(6001);
        context.Response.Body = new MemoryStream();
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = bytes.Length;
        context.Request.ContentType = "application/json";
        controller.ControllerContext = new ControllerContext { HttpContext = context };
    }

    private static Dictionary<string, string> CreateAliPayNotify(long orderId, string amountYuan, RSA rsa)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["out_trade_no"] = orderId.ToString(),
            ["trade_no"] = "ali-trade-1",
            ["app_id"] = "fixture",
            ["passback_params"] = orderId.ToString(),
            ["trade_status"] = "TRADE_SUCCESS",
            ["total_amount"] = amountYuan,
            ["sign_type"] = "RSA2"
        };
        query["sign"] = SignAliPay(query, rsa);
        return query;
    }

    private static string SignAliPay(IDictionary<string, string> query, RSA rsa)
    {
        var raw = string.Join("&", query
            .Where(item => item.Key != "sign" && item.Key != "sign_type" && !string.IsNullOrEmpty(item.Value))
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => $"{item.Key}={item.Value}"));
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(raw), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private static string CreateGoogleOneTimeProductPushBody()
    {
        var notification = new GoogleWebHookInputGooglePlayNotification
        {
            Version = "1.0",
            PackageName = "com.gameframex.c108",
            EventTimeMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
            OneTimeProductNotification = new GoogleWebHookInputOneTimeProductNotification
            {
                Version = "1.0",
                NotificationType = 1,
                PurchaseToken = "purchase-token-1",
                Sku = "9001"
            }
        };
        var dataJson = JsonHelper.Serialize(notification);
        return new GoogleWebHookRequest
        {
            Message = new GoogleWebHookInputMessage
            {
                Data = Convert.ToBase64String(Encoding.UTF8.GetBytes(dataJson)),
                messageId = "message-1"
            },
            Subscription = "subscriptions/c108"
        }.ToString();
    }

    private static string Sha1Hex(string value, Encoding encoding)
    {
        return Convert.ToHexString(SHA1.HashData(encoding.GetBytes(value))).ToLowerInvariant();
    }

    private static Guid LongToGuidExact(long value)
    {
        var valueBytes = BitConverter.GetBytes(value);
        var guidBytes = new byte[16];
        guidBytes[3] = valueBytes[0];
        guidBytes[2] = valueBytes[1];
        guidBytes[1] = valueBytes[2];
        guidBytes[0] = valueBytes[3];
        guidBytes[5] = valueBytes[4];
        guidBytes[4] = valueBytes[5];
        guidBytes[7] = valueBytes[6];
        guidBytes[6] = valueBytes[7];
        return new Guid(guidBytes);
    }

    private sealed class CallbackPaymentFactory : IPaymentChannelFactory
    {
        private readonly Dictionary<string, IPaymentOptionSetting[]> _settings;

        private CallbackPaymentFactory(Dictionary<string, IPaymentOptionSetting[]> settings)
        {
            _settings = settings;
        }

        public static CallbackPaymentFactory WithAliPay(string publicKey)
        {
            return new CallbackPaymentFactory(new Dictionary<string, IPaymentOptionSetting[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["alipay"] = new IPaymentOptionSetting[] { new AliPayOptionSetting("fixture") { AliPayPublicKey = publicKey, AliPayCharset = "UTF-8", AliPaySignType = "RSA2" } }
            });
        }

        public static CallbackPaymentFactory WithXsolla(string secret)
        {
            return new CallbackPaymentFactory(new Dictionary<string, IPaymentOptionSetting[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["xsolla"] = new IPaymentOptionSetting[] { new XsollaPayOptionSetting { XsollaPaymentWebHookSecretKey = secret } }
            });
        }

        public static CallbackPaymentFactory WithGoogle()
        {
            return new CallbackPaymentFactory(new Dictionary<string, IPaymentOptionSetting[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["google"] = new IPaymentOptionSetting[] { new GooglePaymentOptionSetting { GooglePaymentPackageName = "com.gameframex.c108", GooglePaymentPubSubPushAudience = "audience", GooglePaymentPubSubPushServiceAccountEmail = "push@example.test" } }
            });
        }

        public static CallbackPaymentFactory WithApple(string rootCertificatePem)
        {
            return new CallbackPaymentFactory(new Dictionary<string, IPaymentOptionSetting[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["apple"] = new IPaymentOptionSetting[] { new ApplePaymentOptionSetting { ApplePaymentBundleId = "com.gameframex.c108", ApplePaymentRootCertificate = rootCertificatePem, ApplePaymentEnvironment = "production" } }
            });
        }

        public IPaymentChannelHandler GetHandler(string channelName)
        {
#pragma warning disable CS8603 // 测试桩：本工厂只为回调路由注册 OptionSetting，不返回 Handler
            return null;
#pragma warning restore CS8603
        }

        public bool IsSupported(string channelName)
        {
            return _settings.ContainsKey(channelName);
        }

        public IEnumerable<string> GetSupportedChannels()
        {
            return _settings.Keys;
        }

        public IPaymentOptionSetting GetOptionSetting(string channelName)
        {
#pragma warning disable CS8603 // 测试桩：FirstOrDefault 未命中返回 null，与 IPaymentOptionSettingProvider 契约一致
            return GetOptionSettings(channelName).FirstOrDefault();
#pragma warning restore CS8603
        }

        public IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName)
        {
            return _settings.TryGetValue(channelName, out var settings) ? settings : Array.Empty<IPaymentOptionSetting>();
        }
    }

    private sealed class TestGooglePubSubPushAuthenticator : IGooglePubSubPushAuthenticator
    {
        private readonly bool _result;

        public TestGooglePubSubPushAuthenticator(bool result)
        {
            _result = result;
        }

        public Task<bool> ValidateAsync(string authorizationHeader, IReadOnlyCollection<GooglePaymentOptionSetting> settings)
        {
            return Task.FromResult(_result);
        }
    }

    private sealed class TestGooglePlayPurchaseService : IGooglePlayPurchaseService
    {
        private readonly GooglePlayPurchaseVerificationResponse _result;

        public TestGooglePlayPurchaseService(GooglePlayPurchaseVerificationResponse result)
        {
            _result = result;
        }

        public Task<GooglePlayPurchaseVerificationResponse> VerifyPurchaseAsync(IReadOnlyCollection<GooglePaymentOptionSetting> settings, string packageName, string productId, string purchaseToken)
        {
            return Task.FromResult(_result);
        }

        public Task<bool> AcknowledgePurchaseAsync(GooglePaymentOptionSetting setting, string packageName, string productId, string purchaseToken, string? developerPayload = null)
        {
            return Task.FromResult(true);
        }
    }

    private sealed class AppleJwsTestMaterial : IDisposable
    {
        private readonly ECDsa _leafKey;
        private readonly X509Certificate2 _leafCertificate;
        private readonly X509Certificate2 _rootCertificate;

        private AppleJwsTestMaterial(ECDsa leafKey, X509Certificate2 leafCertificate, X509Certificate2 rootCertificate)
        {
            _leafKey = leafKey;
            _leafCertificate = leafCertificate;
            _rootCertificate = rootCertificate;
            RootCertificatePem = rootCertificate.ExportCertificatePem();
        }

        public string RootCertificatePem { get; }

        public static AppleJwsTestMaterial Create()
        {
            var now = DateTimeOffset.UtcNow;
            var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var rootRequest = new CertificateRequest("CN=C108 Apple Root", rootKey, HashAlgorithmName.SHA256);
            rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.DigitalSignature, true));
            using (var rootWithKey = rootRequest.CreateSelfSigned(now.AddDays(-1), now.AddDays(1)))
            {
                var rootCertificate = X509CertificateLoader.LoadCertificate(rootWithKey.Export(X509ContentType.Cert));

                var leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var leafRequest = new CertificateRequest("CN=C108 Apple Leaf", leafKey, HashAlgorithmName.SHA256);
                leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
                var serial = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                var leafCertificate = leafRequest.Create(rootWithKey, now.AddDays(-1), now.AddDays(1), serial);

                return new AppleJwsTestMaterial(leafKey, leafCertificate, rootCertificate);
            }
        }

        public string Sign<T>(T payload)
        {
            var headerJson = JsonSerializer.Serialize(new
            {
                alg = "ES256",
                x5c = new[]
                {
                    Convert.ToBase64String(_leafCertificate.RawData),
                    Convert.ToBase64String(_rootCertificate.RawData)
                }
            });
            var payloadJson = JsonHelper.Serialize(payload);
            var signingInput = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(headerJson)) + "." + Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payloadJson));
            var signature = _leafKey.SignData(Encoding.UTF8.GetBytes(signingInput), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            return signingInput + "." + Base64UrlEncoder.Encode(signature);
        }

        public void Dispose()
        {
            _leafCertificate.Dispose();
            _rootCertificate.Dispose();
            _leafKey.Dispose();
        }
    }

    [Fact]
    public async Task RegisteredApple_HistoricalVersionSurvivesRotationForInheritedOrderOnly()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, "apple");
            SeedInheritingChild(db, 6004);
            db.SeedPackage(6002, "payments.other");
            db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
            var app = db.TestApplication.Id;
            var config = new GamePaymentConfigEntity
            {
                Id = 301, ApplicationId = app, PackageId = 6001,
                PayChannel = "apple", IsEnabled = true, IsDeleted = false, ConfigJson = "{}", Remark = ""
            };
            foreach (var bundle in new[] { "old.bundle", "new.bundle" })
            {
                config.ConfigJson = JsonSerializer.Serialize(new { ApplePaymentBundleId = bundle });
                var transaction = await db.MainDb.Ado.UseTranAsync(async () =>
                {
                    if (config.CurrentVersionId == null)
                    {
                        await db.MainDb.Insertable(config).ExecuteCommandAsync();
                    }

                    await PaymentVersions.PublishAsync(db.MainDb, config, config.ConfigJson);
                });
                Assert.True(transaction.IsSuccess, transaction.ErrorMessage);
                if (bundle == "old.bundle")
                {
                    await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => new GamePlayerOrderEntity
                        {
                            SourcePackageId = 6004, EffectivePackageId = 6001, PaymentConfigVersionId = config.CurrentVersionId,
                            Status = GamePlayerOrderStatusEnum.Shipped, ExpiresAt = 1, IsSandbox = false
                        })
                        .Where(o => o.Id == 7001).ExecuteCommandAsync();
                }
            }

            var context = db.CreateHttpContext(6001);
            context.Items[GameFrameX.Core.Middleware.PublicCallbackRouteContext.ItemKey] = true;
            var provider = new PaymentOptionSettingProvider(db.MainDb, new HttpContextAccessor { HttpContext = context });
            var candidates = provider.GetOptionSettings<ApplePaymentOptionSetting>("apple").ToList();
            Assert.Equal(new[] { "new.bundle", "old.bundle" }, candidates.Select(c => c.ApplePaymentBundleId));
            Assert.NotNull(CallbackVersions.Accept(context, candidates.Where(c => c.ApplePaymentBundleId == "old.bundle")));
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, context, order));
            Assert.Equal(6004, order.SourcePackageId);
            var wrong = db.CreateHttpContext(6002);
            wrong.Items[GameFrameX.Core.Middleware.PublicCallbackRouteContext.ItemKey] = true;
            Assert.Empty(new PaymentOptionSettingProvider(db.MainDb, new HttpContextAccessor { HttpContext = wrong }).GetOptionSettings("apple"));
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, wrong, order));
        }
    }

    [SkippableTheory]
    [InlineData("alipay", 200)]
    [InlineData("google", 200)]
    [InlineData("xsolla", 200)]
    [InlineData("apple", 409, true)]
    [InlineData("apple", 409, true, true)]
    [InlineData("apple", 409, false)]
    public async Task PaidCrash_Postgres_LosingCallbackNeedsNoFurtherNotification(string channel, int expectedStatus, bool interrupt = true, bool peerFirst = false)
    {
        Skip.IfNot(SqlSugar.PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            using (var db = new ClientApiTestDb(database))
            {
                using (var peer = new ClientApiTestDb(database))
                {
                    SeedOrderGraph(db, 7001, channel, channel == "xsolla" ? "9007001" : null);
                    var json = channel == "alipay" ? JsonSerializer.Serialize(new AliPayOptionSetting("merchant")) : JsonSerializer.Serialize(new { ApplePaymentBundleId = "com.gameframex.c108", GooglePaymentPackageName = "game" });
                    var config = new GamePaymentConfigEntity
                    {
                        Id = 301, ApplicationId = db.TestApplication.Id, PackageId = 6001,
                        PayChannel = channel, IsEnabled = true, IsDeleted = false, ConfigJson = json, Remark = ""
                    };
                    var publication = await db.MainDb.Ado.UseTranAsync(async () =>
                    {
                        await db.MainDb.Insertable(config).ExecuteCommandAsync();
                        await PaymentVersions.PublishAsync(db.MainDb, config, json);
                    });
                    Assert.True(publication.IsSuccess, publication.ErrorMessage);
                    db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => o.PaymentConfigVersionId == config.CurrentVersionId)
                        .Where(o => o.Id == 7001).ExecuteCommand();
                    var handler = CallbackGameServerHandler.Create();
                    using (var rsa = RSA.Create(2048))
                    {
                        using (var appleMaterial = AppleJwsTestMaterial.Create())
                        {
                            GamePlayerOrderController Prepare(ClientApiTestDb connection)
                            {
                                GamePlayerOrderController controller;
                                if (channel == "alipay")
                                {
                                    controller = CreateController(connection, handler, CallbackPaymentFactory.WithAliPay(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
                                    AttachQuery(controller, connection, CreateAliPayNotify(7001, "6.50", rsa));
                                }
                                else
                                {
                                    if (channel == "google")
                                    {
                                        var purchaseService = new TestGooglePlayPurchaseService(new GooglePlayPurchaseVerificationResponse
                                        {
                                            Setting = new GooglePaymentOptionSetting(),
                                            PaidAmount = 6.50m, Currency = "CNY",
                                            Purchase = new ProductPurchase
                                            {
                                                OrderId = "google-provider-order-1",
                                                ObfuscatedExternalAccountId = "7001",
                                                PurchaseState = 0,
                                                PurchaseType = 1,
                                                AcknowledgementState = 1
                                            }
                                        });
                                        controller = CreateController(connection, handler, CallbackPaymentFactory.WithGoogle(),
                                            new TestGooglePubSubPushAuthenticator(true), purchaseService);
                                        AttachBody(controller, connection, CreateGoogleOneTimeProductPushBody());
                                        controller.Request.Headers.Authorization = "Bearer valid";
                                    }
                                    else
                                    {
                                        if (channel == "apple")
                                        {
                                            var appAccountToken = LongToGuidExact(7001).ToString();
                                            var transactionJws = appleMaterial.Sign(new JWSTransactionDecodedPayload
                                            {
                                                Price = 6500, Currency = "CNY",
                                                TransactionId = "apple-transaction-1",
                                                BundleId = "com.gameframex.c108",
                                                OriginalTransactionId = "apple-original-1",
                                                AppAccountToken = appAccountToken,
                                                ProductId = "9001",
                                                Environment = ApplePayEnvironment.Production
                                            });
                                            var signedPayload = appleMaterial.Sign(new ResponseBodyV2DecodedPayload
                                            {
                                                NotificationType = NotificationTypeV2.ONE_TIME_CHARGE,
                                                NotificationUUID = "c108-apple-notification",
                                                Version = "2.0",
                                                Data = new Data
                                                {
                                                    BundleId = "com.gameframex.c108",
                                                    Environment = ApplePayEnvironment.Production,
                                                    SignedTransactionInfo = transactionJws
                                                }
                                            });
                                            var body = JsonHelper.Serialize(new ResponseBodyV2 { SignedPayload = signedPayload });
                                            controller = CreateController(connection, handler, CallbackPaymentFactory.WithApple(appleMaterial.RootCertificatePem));
                                            AttachBody(controller, connection, body);
                                        }
                                        else
                                        {
                                            var secret = "xsolla-secret";
                                            var body = JsonSerializer.Serialize(new
                                            {
                                                notification_type = "order_paid",
                                                transaction = new { external_id = "7001" },
                                                order = new { id = 9007001, mode = "default", amount = "6.50", currency = "USD" },
                                                user = new { external_id = "3001" }
                                            });
                                            controller = CreateController(connection, handler, CallbackPaymentFactory.WithXsolla(secret));
                                            AttachBody(controller, connection, body);
                                            controller.Request.Headers.Authorization = "Signature " + Sha1Hex($"{body}{secret}", Encoding.ASCII);
                                        }
                                    }
                                }

                                return controller;
                            }

                            var second = Prepare(peer);
                            var first = Prepare(db);
                            // 以一笔未提交的同 行写入排队两个会话（不使用数据库锁）：两者都已读到未付款，并在执行条件更新处等待该事务结束。
                            object? response = null;
                            await using (var blocker = new Npgsql.NpgsqlConnection(database.ConnectionString))
                            {
                                await blocker.OpenAsync();
                                await using (var transaction = await blocker.BeginTransactionAsync())
                                {
                                    await using (var holding = new Npgsql.NpgsqlCommand("UPDATE game_player_order_entity SET row_version = row_version WHERE id=7001", blocker, transaction))
                                    {
                                        Assert.Equal(1, await holding.ExecuteNonQueryAsync());
                                    }

                                    // 谁插入唯一采购意图谁才是认领方。两条连接均在提交后的首个 SQL 处注入中断。
                                    var interrupted = new bool[2];

                                    void InterruptAfterCommit(ClientApiTestDb connection, int index)
                                    {
                                        var inserted = false;
                                        connection.MainDb.Aop.OnLogExecuting = (sql, _) =>
                                        {
                                            if (sql.TrimStart().StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) &&
                                                sql.Contains("game_player_order_fulfillment_entity", StringComparison.OrdinalIgnoreCase))
                                            {
                                                inserted = true;
                                            }

                                            if (!interrupt || !inserted || connection.MainDb.Ado.Transaction != null || interrupted[index])
                                            {
                                                return;
                                            }

                                            interrupted[index] = true;
                                            throw new InvalidOperationException("模拟付款后中断");
                                        };
                                    }

                                    var replies = new object?[2];

                                    async Task<Exception?> Invoke(GamePlayerOrderController controller, int index)
                                    {
                                        // SqlSugarScope 的 AOP 绑定到当前异步上下文，必须在 SuppressFlow 后的实际请求内注册。
                                        var connection = index == 0 ? db : peer;
                                        InterruptAfterCommit(connection, index);
                                        try
                                        {
                                            return await Record.ExceptionAsync(async () => { replies[index] = await Notify(controller); });
                                        }
                                        finally
                                        {
                                            connection.MainDb.Aop.OnLogExecuting = null;
                                        }
                                    }

                                    Task<Exception?> InvokePeer()
                                    {
                                        using (ExecutionContext.SuppressFlow())
                                        {
                                            return Task.Run(() => Invoke(second, 1));
                                        }
                                    }

                                    var leading = peerFirst ? InvokePeer() : Invoke(first, 0);
                                    await WaitForUpdates(1);
                                    var trailing = peerFirst ? Invoke(first, 0) : InvokePeer();
                                    var firstCall = peerFirst ? trailing : leading;
                                    var secondCall = peerFirst ? leading : trailing;
                                    await WaitForUpdates(2);
                                    await transaction.CommitAsync();
                                    var errors = await Task.WhenAll(firstCall, secondCall);
                                    int losingIndex;
                                    if (interrupt)
                                    {
                                        Assert.NotEqual(interrupted[0], interrupted[1]);
                                        losingIndex = interrupted[0] ? 1 : 0;
                                    }
                                    else
                                    {
                                        Assert.All(errors, error => Assert.Null(error));
                                        losingIndex = first.Response.StatusCode == 409 ? 0 : 1;
                                        var successful = losingIndex == 0 ? second : first;
                                        Assert.Equal(200, successful.Response.StatusCode);
                                        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(replies[1 - losingIndex]!)));
                                    }

                                    Assert.Null(errors[losingIndex]);
                                    response = Assert.IsAssignableFrom<object>(replies[losingIndex]);
                                    var losingController = losingIndex == 0 ? first : second;
                                    Assert.Equal(expectedStatus, losingController.Response.StatusCode);
                                    Assert.Single(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());

                                    async Task WaitForUpdates(int count)
                                    {
                                        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                                        {
                                            await using (var waiting = new Npgsql.NpgsqlCommand(@"
                SELECT count(*) FROM pg_stat_activity WHERE datname=current_database()
                AND wait_event_type='Lock' AND query ILIKE '%UPDATE%game_player_order_entity%'
                ", blocker))
                                            {
                                                while (true)
                                                {
                                                    await using (var refresh = new Npgsql.NpgsqlCommand("SELECT pg_stat_clear_snapshot()", blocker))
                                                    {
                                                        await refresh.ExecuteNonQueryAsync(timeout.Token);
                                                        if (Convert.ToInt32(await waiting.ExecuteScalarAsync(timeout.Token)) == count)
                                                        {
                                                            return;
                                                        }

                                                        await Task.Delay(25, timeout.Token);
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            Assert.Equal(expectedStatus == 200, ClientApiResultReader.Code(ClientApiResultReader.Read(response)) == 0);
                            var shippedInline = !interrupt || expectedStatus == 200;
                            // 胜出的回调在验付提交后中断：落败回调重放时订单已付款，直接内联投递并结算，无需渠道再次通知。
                            if (shippedInline)
                            {
                                Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
                            }
                            else
                            {
                                // 409 的落败回调不投递：订单停在已付款未发货，同一事务已占位，由后续的投递入口接管。
                                Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                                Assert.Empty(handler.RequestPaths);
                                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, Assert.Single(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList()).Status);
                                var delivered = await CallbackGameServerHandler.CreateDispatcher(db, handler).DeliverAsync(7001);
                                Assert.Equal(FulfillmentOutcome.Settled, delivered.Outcome);
                            }

                            var status = db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status;
                            Assert.True(status == GamePlayerOrderStatusEnum.Shipped,
                                $"{channel} HTTP {expectedStatus}, shippedInline={shippedInline}, after delivery {status}, grants={handler.Count("/game/api/req_player_send_item")}");
                            var ledger = Assert.Single(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
                            Assert.Equal(GamePlayerOrderFulfillmentTypeEnum.Purchase, ledger.Type);
                            Assert.Equal($"purchase:{db.TestApplication.Id}:7001", ledger.IdempotencyKey);
                            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
                            Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
                            Assert.Equal(1, handler.GameServer.ReceiptCount);
                            Assert.Equal(650, db.MainDb.Queryable<GamePlayerEntity>().Single().AllRecharge);

                            async Task<object> Notify(GamePlayerOrderController controller)
                            {
                                return channel switch
                                {
                                    "alipay" => await controller.NotifyAliPay(),
                                    "google" => await controller.NotifyGoogle(),
                                    "apple" => await controller.NotifyApple(),
                                    _ => await controller.NotifyXsolla()
                                };
                            }
                        }
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData("apple")]
    [InlineData("xsolla")]
    public async Task RegisteredEndpoint_RotationCannotAuthorizeLaterChild(string channel)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7001, channel);
            SeedInheritingChild(db, 6004);
            db.SeedPackage(6002, "payments.other");
            var original = await RegisterEndpointAsync(db, channel);
            SeedInheritingChild(db, 6005);
            // 已登记子包换母包不撤销旧单。后来新增的同应用子包不得借轮换自动获权。
            var child = db.SeedPackage(6004, "payments.child.6004");
            child.ParentPackageId = 6002;
            await db.MainDb.Updateable(child).ExecuteCommandAsync();
            var rotated = await RegisterEndpointAsync(db, channel);
            Assert.NotEqual(original, rotated);
            var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
            order.IsSandbox = false;
            order.SourcePackageId = 6004;
            order.PaymentConfigVersionId = original;
            Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6002), order));
            order.SourcePackageId = 6005;
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
            order.PaymentConfigVersionId = rotated;
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
            order.SourcePackageId = 6002;
            Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
            order.SourcePackageId = 6001;
            Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(6001), order));
        }
    }

    [SkippableTheory]
    [InlineData("apple")]
    [InlineData("xsolla")]
    public async Task RegisteredEndpoint_Postgres_RequiresOriginalAuthorization(string channel)
    {
        Skip.IfNot(SqlSugar.PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            using (var db = new ClientApiTestDb(database))
            {
                SeedOrderGraph(db, 7001, channel);
                db.SeedPackage(101, "registered.parent");
                db.SeedPackage(102, "registered.other");
                SeedInheritingChild(db, 104, 101);
                var original = await RegisterEndpointAsync(db, channel, 101);
                SeedInheritingChild(db, 105, 101);
                var rotated = await RegisterEndpointAsync(db, channel, 101);
                var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
                order.IsSandbox = false;
                order.EffectivePackageId = 101;
                order.SourcePackageId = 104;
                order.PaymentConfigVersionId = original;
                Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(101), order));
                Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(102), order));
                order.PaymentConfigVersionId = rotated;
                Assert.True(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(101), order));
                order.SourcePackageId = 105;
                Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(101), order));
                order.SourcePackageId = 104;
                foreach (var invalid in new string?[] { null, "[]", "invalid" })
                {
                    await db.MainDb.Updateable<GamePaymentConfigVersionEntity>()
                        .SetColumns(v => new GamePaymentConfigVersionEntity { AuthorizedChildPackageIdsJson = invalid })
                        .Where(v => v.Id == rotated).ExecuteCommandAsync();
                    Assert.False(await CommerceOwnership.OrderMatchesAsync(db.MainDb, db.CreateHttpContext(101), order));
                }
            }
        }
    }

    private static void SeedInheritingChild(ClientApiTestDb db, long id, long parent = 6001)
    {
        var child = db.SeedPackage(id, $"payments.child.{id}");
        child.ParentPackageId = parent;
        child.PlatformInheritanceMode = InheritanceModeEnum.Inherit;
        child.PackageKind = PackageKindEnum.Derived;
        db.MainDb.Updateable(child).ExecuteCommand();
    }

    private static async Task<long> RegisterEndpointAsync(ClientApiTestDb db, string channel, long parent = 6001)
    {
        db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
        var config = db.MainDb.Queryable<GamePaymentConfigEntity>().First() ??
                     new GamePaymentConfigEntity
                     {
                         Id = 301, ApplicationId = db.TestApplication.Id, PackageId = parent,
                         PayChannel = channel, IsEnabled = true, IsDeleted = false, Remark = ""
                     };
        config.ConfigJson = JsonSerializer.Serialize(new { ApplePaymentBundleId = "fixture.bundle" });
        var transaction = await db.MainDb.Ado.UseTranAsync(async () =>
        {
            if (config.CurrentVersionId == null)
            {
                await db.MainDb.Insertable(config).ExecuteCommandAsync();
            }

            await PaymentVersions.PublishAsync(db.MainDb, config, config.ConfigJson);
        });
        Assert.True(transaction.IsSuccess, transaction.ErrorMessage);
        return config.CurrentVersionId!.Value;
    }
}

/// <summary>
/// 渠道回调测试的游戏服：发货线协议三条路由交给 <see cref="FakeGameServerHandler"/> 出按键幂等的终局回执，
/// 其余路径沿用通用假应答；同时记录全部请求路径，供断言未触发发货。
/// </summary>
internal sealed class CallbackGameServerHandler : DelegatingHandler
{
    private readonly List<string> _requestPaths = new();

    private CallbackGameServerHandler(ClientApiRecordingHttpHandler inner) : base(inner)
    {
        GameServer = new FakeGameServerHandler(TimeProvider.System);
    }

    public static CallbackGameServerHandler Create()
    {
        return new CallbackGameServerHandler(ClientApiRecordingHttpHandler.WithGameServerDefaults());
    }

    public FakeGameServerHandler GameServer { get; }

    public IReadOnlyList<string> RequestPaths => _requestPaths;

    public int Count(string path)
    {
        return _requestPaths.Count(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
    }

    public void SetJson(string pathOrUrl, string payload)
    {
        ((ClientApiRecordingHttpHandler)InnerHandler!).SetJson(pathOrUrl, payload);
    }

    /// <summary>与回调内联投递同构的投递器：回调中断后由它补投，验证同一账本行只会结算一次。</summary>
    internal static GamePlayerOrderFulfillmentDispatcher CreateDispatcher(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider? clock = null)
    {
        var effectiveClock = clock ?? TimeProvider.System;
        return new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), effectiveClock,
            new GamePlayerOrderFulfillmentIntentService(db.MainDb, effectiveClock));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        _requestPaths.Add(path);
        if (path.EndsWith(FulfillmentClient.GrantRoute, StringComparison.Ordinal)
            || path.EndsWith(FulfillmentClient.QueryRoute, StringComparison.Ordinal)
            || path.EndsWith(FulfillmentClient.RevokeRoute, StringComparison.Ordinal))
        {
            return await GameServer.SendForTestAsync(request, cancellationToken);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}