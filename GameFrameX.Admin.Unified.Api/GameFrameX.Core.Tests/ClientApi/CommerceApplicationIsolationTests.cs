using GameFrameX.Core.Bootstrap;
using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Extension.Cache;
using System.Text;
using System.Text.Json;
using GameFrameX.Core.Cache;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.GameRedeemCode;
using GameFrameX.Client.Api.GameRedeemCode.Dto;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Payment.Abstract;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class CommerceApplicationIsolationTests
{
    private sealed record HttpResult(int Status, JsonElement Root);

    private const long User = 1001;
    private const long OtherApplication = 8_000_000_002;
    private const long OwnPackage = 6001;
    private const long ForeignPackage = 6002;

    [Fact]
    public async Task SharedPlayer_ReceiptVerificationAndReporting_AreIsolated_AndReplayDoesNotVerifyAgain()
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, db.TestApplication.Id, OwnPackage);
            var b = Pay(db, OtherApplication, ForeignPackage);
            var id = SeedReceiptOrder(db, OwnPackage);
            var bId = SeedReceiptOrder(db, ForeignPackage);
            var aOrder = db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == id);
            var bOrder = db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == bId);
            Assert.Equal(db.TestApplication.Id, aOrder.ApplicationId);
            Assert.Equal(2001, aOrder.AreaId);
            Assert.Equal("3001", aOrder.PlayerId);
            Assert.Equal(OtherApplication, bOrder.ApplicationId);
            Assert.Equal(2002, bOrder.AreaId);
            Assert.Equal("3002", bOrder.PlayerId);
            Assert.Equal(60, Data(await b.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = ForeignPackage, OrderId = id }, verifier)).GetProperty("Rcode").GetInt32());
            Assert.NotEqual(0, Code(await b.Report(new GamePlayerOrderReportRequest { UserId = User, PackageId = ForeignPackage, OrderId = id, PayChannel = 7, ProductId = "9001", RealMoney = 1 })));
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == id).Status);
            Assert.Equal(0, Data(await a.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, verifier)).GetProperty("Rcode").GetInt32());
            Assert.Equal(0, Data(await a.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, verifier)).GetProperty("Rcode").GetInt32());
            Assert.Equal(1, verifier.Calls);
            Assert.Single(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
            Assert.NotEqual(0, Code(await a.Report(new GamePlayerOrderReportRequest { UserId = User, PackageId = OwnPackage, OrderId = id, ProductId = "9001", RealMoney = 650 })));
            Assert.Equal(0, Code(await a.Report(new GamePlayerOrderReportRequest { UserId = User, PackageId = OwnPackage, OrderId = id, PayChannel = 7, ProductId = "9001", RealMoney = 650, Currency = "CNY" })));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == id).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == bId).Status);
        }
    }

    [Fact]
    public async Task Pay_AppleTransactionConflict_DoesNotDiscloseForeignOrder_OrVerifyReceipt()
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, db.TestApplication.Id, OwnPackage);
            var ownId = SeedReceiptOrder(db, OwnPackage, 100);
            var foreignId = SeedReceiptOrder(db, ForeignPackage, 100);
            db.MainDb.Updateable<GamePlayerOrderEntity>()
                .SetColumns(x => x.ProviderTransactionId == "foreign-apple-transaction")
                .Where(x => x.OrderId == foreignId).ExecuteCommand();
            var root = ClientApiResultReader.Read(await a.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = ownId, PayChannel = 100, TransactionId = "foreign-apple-transaction" }, verifier));
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(root));
            Assert.DoesNotContain(foreignId, ClientApiResultReader.Message(root));
            Assert.DoesNotContain("foreign-apple-transaction", ClientApiResultReader.Message(root));
            Assert.Equal(0, verifier.Calls);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single(x => x.OrderId == ownId).Status);
        }
    }

    [Fact]
    public async Task ReceiptWithoutRewardSnapshotRemainsPendingAfterReplay()
    {
        using (var database = Graph())
        {
            var verifier = new ReceiptVerifier();
            var controller = Pay(database, database.TestApplication.Id, OwnPackage);
            var orderId = SeedReceiptOrder(database, OwnPackage);
            database.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Content == string.Empty).ExecuteCommand();
            var request = new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = orderId };
            Assert.Equal(7, (await controller.Verify(request, verifier)).Data!.Rcode);
            Assert.Equal(7, (await controller.Verify(request, verifier)).Data!.Rcode);
            Assert.Equal(1, verifier.Calls);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, database.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, database.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().Single().Status);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnconfirmedReceiptCannotCreateFulfillment(bool pending)
    {
        using (var database = Graph())
        {
            var verifier = new ReceiptVerifier { Result = pending ? GamePayVerifyResponse.Pending("pending") : GamePayVerifyResponse.Rejected("invalid") };
            var controller = Pay(database, database.TestApplication.Id, OwnPackage);
            var orderId = SeedReceiptOrder(database, OwnPackage);
            var result = await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = orderId }, verifier);
            if (pending)
            {
                Assert.Equal(7, result.Data!.Rcode);
            }
            else
            {
                Assert.NotEqual(0, Code(result));
            }

            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, database.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
            Assert.Empty(database.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
        }
    }

    [Fact]
    public async Task ReceiptActionsNeverCreateOrdersOrChangeDirectPurchases()
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var controller = Pay(db, db.TestApplication.Id, OwnPackage);
            var orderId = SeedReceiptOrder(db, OwnPackage);
            db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.IsDirectPurchase == true).ExecuteCommand();
            foreach (var key in new[] { orderId, "missing" })
            {
                Assert.NotEqual(0, Code(await controller.Report(new GamePlayerOrderReportRequest { UserId = User, PackageId = OwnPackage, OrderId = key, PayChannel = 7 })));
                Assert.Equal(60, (await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = key }, verifier)).Data!.Rcode);
            }

            Assert.Equal(0, verifier.Calls);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
        }
    }

    [Fact]
    public async Task WebShop_RealPurchaseCallbackReplay_RejectsForeignProductPackageAndSignature()
    {
        using (var db = Graph())
        {
            db.SeedWebShop(5001, "6.50", JsonHelper.Serialize(new[] { new PropertyItemResponse { Id = 11, ItemId = 11, Count = 2 } }));
            db.SeedWebShop(5002, "7.50", "[]", applicationId: OtherApplication);
            db.SeedGoods(11, configId: 90011);
            db.SeedSystemConfig("web_shop_params:6001", WebConfig("secret-a"));
            db.SeedSystemConfig("web_shop_params:6002", WebConfig("secret-b"));
            var handler = CallbackGameServerHandler.Create();
            var a = Shop(db, handler, db.TestApplication.Id, 6001);
            var b = Shop(db, handler, OtherApplication, 6002);
            Assert.Equal(5001, Data(await a.Get(new GameWebShopListRequest { PackageId = OwnPackage }))[0].GetProperty("Id").GetInt64());
            Assert.Equal(5002, Data(await b.Get(new GameWebShopListRequest { PackageId = ForeignPackage }))[0].GetProperty("Id").GetInt64());
            Assert.NotEqual(0, Code(await b.Buy(new GameWebShopBuyRequest { PackageId = ForeignPackage, Id = 5001, AreaId = 2002, PlayerId = 3002, Type = "alipay" })));
            Assert.Empty(handler.RequestPaths);
            db.MainDb.Updateable<GameGoodsEntity>().SetColumns(x => x.ApplicationId == OtherApplication).Where(x => x.Id == 11).ExecuteCommand();
            Assert.NotEqual(0, Code(await a.Buy(new GameWebShopBuyRequest { PackageId = OwnPackage, Id = 5001, AreaId = 2001, PlayerId = 3001, Type = "alipay" })));
            Assert.Empty(handler.RequestPaths);
            Assert.Empty(db.MainDb.Queryable<GamePlayerOrderEntity>().ToList());
            db.MainDb.Updateable<GameGoodsEntity>().SetColumns(x => x.ApplicationId == db.TestApplication.Id).Where(x => x.Id == 11).ExecuteCommand();
            var bought = await a.Buy(new GameWebShopBuyRequest { PackageId = OwnPackage, Id = 5001, AreaId = 2001, PlayerId = 3001, Type = "alipay" });
            Assert.Equal(0, Code(bought));
            var orderId = Data(bought).GetProperty("OrderId").GetString()!;
            Assert.Equal(db.TestApplication.Id, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().ApplicationId);
            Assert.NotEqual(0, Code(await b.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.NotEqual(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.Equal(0, handler.GameServer.GrantCalls);
            Assert.Equal(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-a"))));
            Assert.Equal(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-a"))));
            Assert.Equal(1, handler.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
            Assert.Equal(650, db.MainDb.Queryable<GamePlayerEntity>().Single(x => x.Id == 3001).AllRecharge);
            Assert.Equal(0, db.MainDb.Queryable<GamePlayerEntity>().Single(x => x.Id == 3002).AllRecharge);
            Assert.NotEqual(0, Code(await b.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.Equal(1, handler.GameServer.GrantCalls);
            // 统一账本：A 应用的回调只在 A 应用建一行采购意图并经同一投递器发放；B 应用的角色与账本不受影响。
            var ledger = Assert.Single(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
            Assert.Equal(db.TestApplication.Id, ledger.ApplicationId);
            Assert.Equal(FulfillmentKeys.Purchase(db.TestApplication.Id, orderId), ledger.IdempotencyKey);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
            Assert.Equal(new[] { ledger.IdempotencyKey }, handler.GameServer.SeenKeys.Distinct().ToArray());
        }
    }

    [Fact]
    public async Task Redeem_RejectsForeignCodePlayerAndChannel_BeforeDispatch_AndRecordsOwnReward()
    {
        using (var db = Graph())
        {
            db.InitBusinessTables(typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameRedeemCodeChannelEntity), typeof(GameRedeemCodeChannelPlayerUsageEntity));
            db.SeedRedeemCode(4001, "OWN", 2001, "[]");
            db.SeedRedeemCode(4002, "OTHER", 2002, "[]");
            db.SeedChannel(5001, "foreign-channel", applicationId: OtherApplication);
            db.SeedRedeemCode(4003, "WRONG-CHANNEL", 2001, "[]", channelId: 5001);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = new GameRedeemCodeController(db.Repository<GameRedeemCodeEntity>(), db.Repository<GameRedeemCodeUseRecordEntity>(), db.Repository<GameRedeemCodeChannelEntity>(), db.Repository<GameRedeemCodeChannelPlayerUsageEntity>(), db.Repository<GameAreaEntity>(), new HttpClient(handler));
            PlayerBusinessTestContext.Attach(controller, db, User, packageId: OwnPackage);
            Assert.NotEqual(0, Code(await controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2001, PlayerId = 3001, Code = "OTHER" })));
            Assert.NotEqual(0, Code(await controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2001, PlayerId = 3002, Code = "OWN" })));
            Assert.NotEqual(0, Code(await controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2001, PlayerId = 3001, Code = "WRONG-CHANNEL" })));
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2002, PlayerId = 3002, Code = "OTHER" }));
            Assert.Empty(handler.RequestPaths);
            Assert.Equal(0, Code(await controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2001, PlayerId = 3001, Code = "OWN" })));
            Assert.NotEqual(0, Code(await controller.Consume(new GameRedeemCodeConsumeRequest { PackageId = OwnPackage, AreaId = 2001, PlayerId = 3001, Code = "OWN" })));
            Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
            Assert.Equal(1, db.MainDb.Queryable<GameRedeemCodeEntity>().Single(x => x.Code == "OWN").UsedCount);
            Assert.Equal(0, db.MainDb.Queryable<GameRedeemCodeEntity>().Single(x => x.Code == "OTHER").UsedCount);
            var record = db.MainDb.Queryable<GameRedeemCodeUseRecordEntity>().Single();
            Assert.Equal(2001, record.AreaId);
            Assert.Equal(3001, record.PlayerId);
        }
    }

    [Fact]
    public async Task SignedHttp_PlayerPayment_LegalReceiptLoopAndForeignApplicationRejection()
    {
        await RunSignedPaymentAsync(false);
    }

    [Fact]
    public async Task SignedHttp_CorrectPackageWithForeignToken_RejectsBeforeVerification()
    {
        await RunSignedPaymentAsync(true);
    }

    private static async Task RunSignedPaymentAsync(bool foreignTokenOnly)
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, db.TestApplication.Id, OwnPackage);
            var b = Pay(db, OtherApplication, ForeignPackage);
            using (var host = await PaymentHost(db, verifier))
            {
                using (var client = host.GetTestClient())
                {
                    var Send = SignedSender(db, client, "GamePlayerOrder");
                    var orderId = SeedReceiptOrder(db, OwnPackage);
                    if (foreignTokenOnly)
                    {
                        var denied = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId },
                            db.TestApplication.Id, b.Request.Headers.Authorization.ToString());
                        Assert.Equal(403, denied.Status);
                        Assert.Equal(0, verifier.Calls);
                        var unchanged = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
                        Assert.Equal(orderId, unchanged.OrderId);
                        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, unchanged.Status);
                        return;
                    }

                    var wrongIdentity = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, OtherApplication, a.Request.Headers.Authorization.ToString());
                    // 请求分包不属于签名应用：包身份不成立，按统一错误码拒绝。
                    Assert.Equal(200, wrongIdentity.Status);
                    Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(wrongIdentity.Root));
                    var foreign = await Send("Verify", new { UserId = User, PackageId = ForeignPackage, OrderId = orderId }, OtherApplication, b.Request.Headers.Authorization.ToString());
                    Assert.Equal(60, ClientApiResultReader.Data(foreign.Root).GetProperty("Rcode").GetInt32());
                    var verified = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Data(verified.Root).GetProperty("Rcode").GetInt32());
                    var replay = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Data(replay.Root).GetProperty("Rcode").GetInt32());
                    Assert.Equal(1, verifier.Calls);
                    var report = await Send("Report", new { UserId = User, PackageId = OwnPackage, OrderId = orderId, PayChannel = 7, RealMoney = 650, ProductId = "9001", Currency = "CNY" }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Code(report.Root));
                    Assert.Equal(db.TestApplication.Id, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().ApplicationId);
                    Assert.Null(db.MainDb.Queryable<GamePlayerOrderEntity>().Single().RealMoney);
                }
            }
        }
    }

    private static async Task<IHost> PaymentHost(ClientApiTestDb db, ReceiptVerifier verifier,
        GamePlayerOrderController? purchase = null)
    {
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        return await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddSingleton<global::SqlSugar.ISqlSugarClient>(db.MainDb);
                services.AddSingleton(db.Repository<GamePlayerOrderEntity>());
                services.AddSingleton<IClientApiOptionsProvider>(new FakeOptionsProvider());
                services.AddSingleton<IPayReceiptVerifier>(verifier);
                services.AddSingleton(issuer);
                services.AddSingleton(new ApplicationRuntimeResolver(db.MainDb));
                services.AddSingleton(new ApplicationPlayerProfileService(db.MainDb));
                if (purchase == null)
                {
                    services.AddSingleton<ISignatureKeyResolver>(new SignatureKeyResolver(db.MainDb));
                }

                services.AddSingleton<ICache>(new MemoryCacheService());
                services.AddSingleton<IGameAppRiskEnforcementModeResolver, EnforceSignatures>();
                services.Configure<SignatureValidationOptions>(options => options.IsEnabled = true);
                services.AddHostControllers()
                    .AddApplicationPart(typeof(GamePlayerOrderController).Assembly).AddControllersAsServices();
                if (purchase == null)
                {
                    services.AddSingleton(CreatePayController(db));
                }

                if (purchase != null)
                {
                    services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options => options.JsonSerializerOptions.PropertyNamingPolicy = null);
                    db.InitBusinessTables(typeof(GamePlayerOrderSignatureNonceEntity));
                    services.AddHttpContextAccessor();
                    services.AddSingleton<SignatureKeyResolver>();
                    services.AddSingleton<GameFrameX.Payment.WechatMiniGame.IWeChatMiniGameOptionsProvider>(
                        new GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame.DatabaseMiniGameOptions(db.MainDb));
                    services.AddScoped<ISignatureKeyResolver, GameFrameX.Client.Api.GamePlayerOrder.Services.GamePlayerOrderSignatureResolver>();
                    services.AddSingleton(purchase);
                }
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseMiddleware<SignatureValidationMiddleware>();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
            });
        }).StartAsync();
    }

    // 同一宿主的建单和查询共享防重放缓存，切换控制器时不能重用消息编号。
    private static long _messageIdentifier;

    private static Func<string, object, long, string, Task<HttpResult>> SignedSender(ClientApiTestDb db, HttpClient client, string controller, string? signedPath = null, object? signedBody = null,
        Replay? replay = null)
    {
        async Task<HttpResult> Send(string action, object body, long app, string bearer)
        {
            var path = "/api/" + controller + "/" + action;
            var json = JsonHelper.Serialize(body);
            var bytes = Encoding.UTF8.GetBytes(signedBody == null ? json : JsonHelper.Serialize(signedBody));
            var kid = "player-test-" + app;
            var key = db.MainDb.Queryable<AppSignatureKeyEntity>().Single(x => x.Kid == kid);
            var timestamp = replay?.Timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var mid = (replay?.MessageIdentifier ?? Interlocked.Increment(ref _messageIdentifier)).ToString(CultureInfo.InvariantCulture);
            var message = CanonicalRequestBuilder.BuildV2Message("POST", signedPath ?? path, "", kid, timestamp, mid, bytes);
            var signature = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key.Secret), message));
            using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") })
            {
                request.Headers.Add(SignatureValidationMiddleware.ColaSignatureHeader, $"v2;{kid};{timestamp};{mid};{signature}");
                if (bearer.Length > 0)
                {
                    request.Headers.Add("Authorization", bearer);
                }

                using (var response = await client.SendAsync(request))
                {
                    if (response.StatusCode == global::System.Net.HttpStatusCode.NotFound)
                    {
                        return new HttpResult(404, default);
                    }

                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                    {
                        return new HttpResult((int)response.StatusCode, document.RootElement.Clone());
                    }
                }
            }
        }

        return Send;
    }

    private sealed class EnforceSignatures : IGameAppRiskEnforcementModeResolver
    {
        public RiskEnforcementModeEnum Resolve()
        {
            return RiskEnforcementModeEnum.FailClosed;
        }
    }

    [Fact]
    public async Task SignedOrderCreationRequiresApplicationProofAndQueriesStillRequireBearer()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var purchase = GamePlayerOrderTestContext.CreateController(db);
            var applicationId = db.TestApplication.Id;
            await db.MainDb.Deleteable<SessionKeyEntity>().Where(row => row.ApplicationId == applicationId).ExecuteCommandAsync();
            var request = GamePlayerOrderTestContext.Create(applicationId);
            using (var host = await PaymentHost(db, new ReceiptVerifier(), purchase))
            using (var client = host.GetTestClient())
            {
                const string path = "/api/GamePlayerOrder/Create";
                const string controllerName = "GamePlayerOrder";
                const string actionName = "Create";
                var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
                var creation = Assert.Single(endpoints, endpoint =>
                    string.Equals(endpoint.RoutePattern.RawText?.TrimStart('/'), path[1..], StringComparison.OrdinalIgnoreCase));
                Assert.Equal("POST", Assert.Single(creation.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods));
                var descriptor = creation.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()!;
                Assert.Equal(purchase.GetType().GetMethod(nameof(purchase.Create)), descriptor.MethodInfo);
                var retired = SignedSender(db, client, "GamePlayerOrder");
                foreach (var action in new[] { "CreateOrder", "QueryOrder", "ListPendingOrders" })
                {
                    Assert.Equal(404, (await retired(action, request, applicationId, string.Empty)).Status);
                }

                var removed = SignedSender(db, client, "GameUserPay");
                foreach (var action in new[] { "Create", "Verify", "Query", "Report" })
                {
                    Assert.Equal(404, (await removed(action, request, applicationId, string.Empty)).Status);
                }

                foreach (var otherPath in new[] { "/api/GamePlayerOrder/QueryOrder", "/api/GamePlayerOrder/ListPendingOrders", "/api/GamePlayerOrder/Report", "/api/GamePlayerOrder/Verify" })
                {
                    using (var response = await client.PostAsync(otherPath, null))
                    {
                        Assert.Equal(401, (int)response.StatusCode);
                    }
                }

                using (var unsigned = new HttpRequestMessage(HttpMethod.Post, path)
                           { Content = new StringContent(JsonHelper.Serialize(request), Encoding.UTF8, "application/json") })
                {
                    using (var rejected = await client.SendAsync(unsigned))
                    {
                        Assert.Equal(401, (int)rejected.StatusCode);
                    }
                }

                var send = SignedSender(db, client, controllerName);
                var wrongPath = SignedSender(db, client, controllerName, "/api/GamePlayerOrder/CreateOrder");
                Assert.Equal(401, (await wrongPath(actionName, request, applicationId, string.Empty)).Status);
                Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
                var wrongType = JsonSerializer.SerializeToNode(request)!.AsObject();
                wrongType[nameof(request.AppId)] = applicationId.ToString(CultureInfo.InvariantCulture);
                Assert.Equal(400, (await send(actionName, wrongType, applicationId, string.Empty)).Status);
                wrongType[nameof(request.AppId)] = applicationId;
                wrongType[nameof(request.AccountId)] = GamePlayerOrderTestContext.UserId;
                Assert.Equal(400, (await send(actionName, wrongType, applicationId, string.Empty)).Status);
                var payload = JsonSerializer.SerializeToNode(request)!.AsObject();
                var unknown = payload.DeepClone().AsObject();
                unknown["amountMinor"] = "1";
                Assert.Equal(400, (await send(actionName, unknown, applicationId, string.Empty)).Status);
                payload[nameof(request.Price)] = 1.5m;
                Assert.Equal(400, (await send(actionName, payload, applicationId, string.Empty)).Status);
                Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
                payload[nameof(request.Price)] = 1;
                var changedPrice = payload.DeepClone().AsObject();
                changedPrice[nameof(request.Price)] = 2;
                var signedPrice = SignedSender(db, client, controllerName, signedBody: payload);
                Assert.Equal(401, (await signedPrice(actionName, changedPrice, applicationId, string.Empty)).Status);
                var claims = await db.MainDb.Queryable<GamePlayerOrderSignatureNonceEntity>().CountAsync();
                var repeated = SignedSender(db, client, controllerName,
                    replay: new Replay(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), Interlocked.Increment(ref _messageIdentifier)));
                var created = await repeated(actionName, payload, applicationId, string.Empty);
                Assert.Equal(401, (await repeated(actionName, payload, applicationId, string.Empty)).Status);
                Assert.Equal(claims + 1, await db.MainDb.Queryable<GamePlayerOrderSignatureNonceEntity>().CountAsync());
                Assert.Equal(0, ClientApiResultReader.Code(created.Root));
                var data = ClientApiResultReader.Data(created.Root);
                Assert.Equal(JsonValueKind.Object, data.GetProperty("PayPayload").ValueKind);
                Assert.False(data.TryGetProperty("Token", out _));
                var order = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
                Assert.Equal(12800U, order.Amount);
                Assert.True(order.IsDirectPurchase);
                Assert.Equal(request.AccountId, order.AccountId);
                Assert.Equal(applicationId, order.ApplicationId);
                Assert.False(await db.MainDb.Queryable<GameAppPlayerProfileEntity>().AnyAsync());
                send = SignedSender(db, client, controllerName);
                var query = new { request.PlayerId, request.AreaId, request.PackageId, OrderId = order.OrderId };
                var pending = new { request.PlayerId, request.AreaId, request.PackageId };
                Assert.Equal(403, (await send("QueryOrder", query, applicationId, string.Empty)).Status);
                Assert.Equal(403, (await send("ListPendingOrders", pending, applicationId, string.Empty)).Status);
                var player = PlayerBusinessTestContext.Attach(purchase, db,
                    GamePlayerOrderTestContext.UserId, packageId: request.PackageId);
                var bearer = player.Request.Headers.Authorization.ToString();
                var snapshot = await send("QueryOrder", query, applicationId, bearer);
                Assert.Equal(0, ClientApiResultReader.Code(snapshot.Root));
                Assert.Equal(order.OrderId, ClientApiResultReader.Data(snapshot.Root).GetProperty("OrderId").GetString());
                var page = await send("ListPendingOrders", pending, applicationId, bearer);
                Assert.Equal(0, ClientApiResultReader.Code(page.Root));
                Assert.Contains(ClientApiResultReader.Data(page.Root).GetProperty("Items").EnumerateArray(),
                    item => item.GetProperty("OrderId").GetString() == order.OrderId);
            }
        }
    }

    [Theory]
    [InlineData("package", 70400007)]
    [InlineData("disabled", 70400008)]
    [InlineData("inherit", 70400009)]
    [InlineData("player", 70400010)]
    [InlineData("application", 70200003)]
    [InlineData("account", 70400010)]
    [InlineData("restricted", 70200003)]
    [InlineData("deletedProfile", 70200003)]
    [InlineData("area", 70200003)]
    [InlineData("inactive", 70200003)]
    [InlineData("missingAccount", 70200001)]
    [InlineData("missingApplication", 70200001)]
    [InlineData("success", 0)]
    public async Task PaymentDecision_SignedCreate(string scenario, int expected)
    {
        Assert.Equal(70400011, (int)PaymentErrorCode.PaymentMerchantMismatch);
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var purchase = GamePlayerOrderTestContext.CreateController(db);
            var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id, playerId: scenario == "player" ? "3003" : "3001",
                areaId: scenario == "area" ? "2002" : "2001");
            if (scenario == "package")
            {
                request.PackageId = 0;
            }

            if (scenario is "disabled" or "inherit")
            {
                var mode = scenario == "disabled" ? InheritanceModeEnum.Disable : InheritanceModeEnum.Inherit;
                db.MainDb.Updateable<GameFrameX.Entity.Business.Game.App.GameAppPackageEntity>()
                    .SetColumns(x => x.PlatformInheritanceMode == mode).Where(x => x.Id == CommerceTestContext.PackageId).ExecuteCommand();
            }

            if (scenario == "application")
            {
                request.AppId = 8_000_000_002;
            }

            if (scenario == "account")
            {
                request.AccountId = "888888";
            }

            if (scenario == "inactive")
            {
                await db.MainDb.Updateable<GameUserEntity>().SetColumns(user => user.Status == GameUserStatus.Banned)
                    .Where(user => user.Id == GamePlayerOrderTestContext.UserId).ExecuteCommandAsync();
            }

            if (scenario == "restricted")
            {
                await db.MainDb.Insertable(new GamePenaltyEntity
                {
                    ApplicationId = request.AppId, TargetType = PenaltyTargetTypeEnum.Account, TargetId = request.AccountId,
                    ActionType = PenaltyActionTypeEnum.Ban, Status = PenaltyStatusEnum.Active, Reason = "建单限制", RevokeReason = string.Empty
                }).ExecuteCommandAsync();
            }

            if (scenario == "deletedProfile")
            {
                await db.MainDb.Insertable(new GameAppPlayerProfileEntity
                {
                    ApplicationId = request.AppId, UserId = GamePlayerOrderTestContext.UserId, IsDeleted = true
                }).ExecuteCommandAsync();
            }

            var body = JsonSerializer.SerializeToNode(request)!.AsObject();
            if (scenario == "missingAccount")
            {
                body.Remove(nameof(request.AccountId));
            }

            if (scenario == "missingApplication")
            {
                body.Remove(nameof(request.AppId));
            }

            using (var host = await PaymentHost(db, new ReceiptVerifier(), purchase))
            {
                using (var client = host.GetTestClient())
                {
                    var send = SignedSender(db, client, "GamePlayerOrder");
                    var response = await send("Create", body, db.TestApplication.Id, string.Empty);
                    Assert.Equal(200, response.Status);
                    Assert.Equal(expected, ClientApiResultReader.Code(response.Root));
                    Assert.Equal(scenario == "success" ? 1 : 0, db.MainDb.Queryable<GamePlayerOrderEntity>().Count());
                }
            }
        }
    }

    internal static ClientApiTestDb Graph()
    {
        var db = ClientApiTestDb.CreatePostgres();
        db.SeedApplication(OtherApplication, "commerce-other");
        db.SeedAreaClassify(10);
        db.SeedAreaClassify(20, OtherApplication);
        db.SeedArea(2001, 10);
        db.SeedArea(2002, 20);
        db.SeedPlayer(3001, User, 2001);
        db.SeedPlayer(3002, User, 2002);
        db.SeedPackage(6001, "commerce.a");
        db.SeedPackage(6002, "commerce.b", OtherApplication);
        db.InitBusinessTables(typeof(GamePlayerOrderPolicyEntity), typeof(GamePlayerOrderFulfillmentEntity), typeof(GamePlayerOrderChannelTransactionEntity), typeof(GameFrameX.Entity.Business.Game.App.GameAppPackageEntity));
        db.InitBusinessTables(typeof(GamePlayerOrderEntity), typeof(GameWebShopEntity), typeof(GameGoodsEntity), typeof(SystemConfigEntity));
        return db;
    }

    internal static GamePlayerOrderController Pay(ClientApiTestDb db, long app, long package)
    {
        return PlayerBusinessTestContext.Attach(CreatePayController(db), db, User, app, package);
    }

    /// <summary>
    /// 直连订单控制器：与 <see cref="GamePlayerOrderTestContext.CreateController"/> 同构（账本、投递器、分包与假支付载荷），
    /// 仅把游戏服换成能按发货线协议出终局回执的 <see cref="CallbackGameServerHandler"/>，使上报付款后的内联投递可结算。
    /// </summary>
    private static GamePlayerOrderController CreatePayController(ClientApiTestDb db, CallbackGameServerHandler? handler = null)
    {
        handler ??= CallbackGameServerHandler.Create();
        db.SeedPackage(CommerceTestContext.PackageId, "purchase.fixture");
        if (db.MainDb.CurrentConnectionConfig.DbType == global::SqlSugar.DbType.PostgreSQL &&
            !db.MainDb.Queryable<GamePaymentConfigVersionEntity>().Any(v => v.Id == 801))
        {
            foreach (var id in new long[] { 801, 802 })
            {
                var config = new GamePaymentConfigEntity
                {
                    Id = id + 100, ApplicationId = db.TestApplication.Id,
                    PackageId = CommerceTestContext.PackageId, PayChannel = "wechatminigame", IsSandbox = id == 801,
                    ConfigJson = "fixture", Remark = ""
                };
                db.MainDb.Insertable(config).ExecuteCommand();
                db.MainDb.Insertable(new GamePaymentConfigVersionEntity
                {
                    Id = id, ApplicationId = config.ApplicationId,
                    ConfigId = config.Id, PackageId = config.PackageId, PayChannel = config.PayChannel, IsSandbox = config.IsSandbox,
                    VersionNumber = 1, ConfigJson = "fixture", MerchantFingerprint = "fixture"
                }).ExecuteCommand();
                db.MainDb.Updateable<GamePaymentConfigEntity>().SetColumns(c => c.CurrentVersionId == id)
                    .Where(c => c.Id == config.Id).ExecuteCommand();
            }
        }

        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), TimeProvider.System, intents);
        var controller = new GamePlayerOrderController(
            db.Repository<GamePlayerOrderEntity>(), db.Repository<GamePlayerEntity>(), new HttpClient(handler, false),
            dispatcher,
            new GamePlayerOrderRefundService(db.MainDb, intents, dispatcher, TimeProvider.System),
            null!, null!, null!,
            new IPurchasePaymentPayloadProvider[] { new FakePurchasePaymentPayloadProvider() },
            Microsoft.Extensions.Options.Options.Create(new GamePlayerOrderOptions { CursorSigningKeys = { GamePlayerOrderTestContext.CursorKey } }),
            TimeProvider.System,
            new ClientApiTestHttpClientFactory(handler),
            new GameFrameX.Payment.WechatMiniGame.WeChatMiniGameOptionsProvider(new GamePlayerOrderOptions
            {
                WeChatMiniGames =
                {
                    WeChatMiniGameDeliveryTests.Options("sandbox", db.TestApplication.Id),
                    WeChatMiniGameDeliveryTests.Options("release", db.TestApplication.Id)
                }
            }), new GamePlayerOrderPaymentService(db.MainDb, TimeProvider.System));
        return controller;
    }

    private static GameWebShopController Shop(ClientApiTestDb db, CallbackGameServerHandler handler, long app, long package)
    {
        // 与 CreatePayController 同构：回调内联投递共用账本、投递器与能出终局回执的游戏服。
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), TimeProvider.System, intents);
        var result = PlayerBusinessTestContext.Attach(new GameWebShopController(new HttpClient(handler, false), db.Repository<GameWebShopEntity>(), db.Repository<GamePlayerEntity>(), db.Repository<GameAreaEntity>(), db.Repository<GamePlayerOrderEntity>(), db.Repository<SystemConfigEntity>(), intents, dispatcher,
            new GamePlayerOrderPaymentService(db.MainDb, TimeProvider.System),
            TimeProvider.System), db, User, app, package);
        result.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = package;
        return result;
    }

    internal static string SeedReceiptOrder(ClientApiTestDb database, long packageId, int channel = 7)
    {
        var own = packageId == OwnPackage;
        var order = database.SeedOrder(packageId, own ? 3001 : 3002, own ? 2001 : 2002, channel.ToString(),
            amount: 650, productId: "9001", packageId: packageId);
        database.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => new GamePlayerOrderEntity { AccountId = User.ToString() })
            .Where(row => row.Id == order.Id).ExecuteCommand();
        return order.OrderId;
    }

    private static JsonElement Data<T>(T result)
    {
        return ClientApiResultReader.Data(ClientApiResultReader.Read(result!));
    }

    private static int Code<T>(T result)
    {
        return ClientApiResultReader.Code(ClientApiResultReader.Read(result!));
    }

    private static string WebConfig(string key)
    {
        return JsonHelper.Serialize(new GameWebConfig { Sign = key, Pid = "1001", Type = "alipay", NotifyUrl = "https://client.example.test", ReturnUrl = "https://client.example.test/return" });
    }

    private static GameWebShopBuyNotifyRequest Notify(string orderId, string key)
    {
        var result = new GameWebShopBuyNotifyRequest { Pid = 1001, TradeNo = "provider-" + orderId, OutTradeNo = orderId, Type = "alipay", Name = "Shop", Money = 6.50m, TradeStatus = "TRADE_SUCCESS", Param = "{}", SignType = "MD5" };
        result.Sign = GameWebShopController.CreateMd5Sign(new Dictionary<string, string> { ["pid"] = "1001", ["trade_no"] = result.TradeNo, ["out_trade_no"] = orderId, ["type"] = result.Type, ["name"] = result.Name, ["money"] = result.Money.ToString(CultureInfo.InvariantCulture), ["trade_status"] = result.TradeStatus, ["param"] = result.Param }, key);
        return result;
    }

    private sealed class ReceiptVerifier : IPayReceiptVerifier
    {
        public Func<Task>? BeforeReturn { get; init; }
        public GamePayVerifyResponse? Result { get; init; }
        public int Calls { get; private set; }

        public async Task<GamePayVerifyResponse> VerifyAsync(GamePlayerOrderEntity order, GamePlayerOrderVerifyRequest request)
        {
            Calls++;
            if (BeforeReturn != null)
            {
                await BeforeReturn();
            }

            if (Result != null)
            {
                return Result;
            }

            var receipt = GamePayVerifyResponse.Succeeded("provider-" + order.OrderId, "9001", "{}");
            receipt.PaidAmount = 6.50m;
            receipt.Currency = "CNY";
            return receipt;
        }
    }

    /// <summary>重放同一时间戳与消息编号的签名请求，验证防重放拒绝。</summary>
    private sealed record Replay(long Timestamp, long MessageIdentifier);

    [Theory]
    [InlineData(1, "USD")]
    [InlineData(2, "EUR")]
    [InlineData(650, "USD")]
    public async Task RoundFour_ReportWithoutConfirmedPaymentCannotChangeOrder(long amount, string currency)
    {
        using var db = Graph();
        var controller = Pay(db, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Currency == "USD").Where(row => row.OrderId == id).ExecuteCommand();
        Assert.NotEqual(0, Code(await controller.Report(new GamePlayerOrderReportRequest
        {
            UserId = User, PackageId = OwnPackage, OrderId = id,
            PayChannel = 7, ProductId = "9001", RealMoney = amount, Currency = currency
        })));
        Assert.Equal("USD", db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Currency);
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
    }

    [Fact]
    public async Task RoundFour_ReceiptReplayRequiresConfirmedTransaction()
    {
        using var database = Graph();
        var controller = Pay(database, database.TestApplication.Id, OwnPackage);
        var orderId = SeedReceiptOrder(database, OwnPackage);
        database.MainDb.Updateable<GamePlayerOrderEntity>()
            .SetColumns(row => new GamePlayerOrderEntity { Status = GamePlayerOrderStatusEnum.NotShipped, ReceiptJson = "{}", ProviderTransactionId = "receipt" })
            .Where(row => row.OrderId == orderId).ExecuteCommand();
        await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = orderId }, new ReceiptVerifier());
        Assert.Empty(database.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
        Assert.Empty(database.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
    }

    [Fact]
    public async Task RoundFour_VerifyWithoutPriceCannotClaim()
    {
        using var db = Graph();
        var controller = Pay(db, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        var verifier = new ReceiptVerifier { Result = GamePayVerifyResponse.Succeeded("receipt", "9001", "{}") };
        await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, verifier);
        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
    }


    [Theory]
    [InlineData(1, "USD")]
    [InlineData(2, "EUR")]
    public async Task RoundFour_VerifyMismatchedPriceCannotClaim(int minor, string currency)
    {
        using var db = Graph();
        var controller = Pay(db, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Currency == "USD").Where(row => row.OrderId == id).ExecuteCommand();
        var receipt = GamePayVerifyResponse.Succeeded("receipt", "9001", "{}");
        receipt.PaidAmount = minor / 100m;
        receipt.Currency = currency;
        await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, new ReceiptVerifier { Result = receipt });
        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
    }

    [Theory]
    [InlineData("game_player_order_fulfillment_entity")]
    [InlineData("game_player_order_channel_transaction_entity")]
    public async Task RoundFour_ReceiptInterruptionRollsBackBeforeRecovery(string table)
    {
        using var db = Graph();
        using var handler = CallbackGameServerHandler.Create();
        var controller = PlayerBusinessTestContext.Attach(CreatePayController(db, handler), db, User, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        var request = new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id };
        var hooks = db.MainDb.Aop;
        hooks.OnLogExecuting = (sql, _) =>
        {
            if (sql.TrimStart().StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) && sql.Contains(table, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("before-commit");
            }
        };
        var error = await Record.ExceptionAsync(() => controller.Verify(request, new ReceiptVerifier()));
        hooks.OnLogExecuting = null;
        Assert.Contains("before-commit", error?.ToString());
        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToList());
        Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
        Assert.Equal(0, handler.GameServer.GrantCalls);
        Assert.Equal(0, (await controller.Verify(request, new ReceiptVerifier())).Data!.Rcode);
        Assert.Equal(1, handler.GameServer.GrantCalls);
        Assert.Equal(ChannelTransactionResult.Confirmed, db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().Single().Result);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().Single().Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RoundFour_ReceiptAndCallbackShareOneConfirmation(bool callbackFirst)
    {
        using var db = Graph();
        using var handler = CallbackGameServerHandler.Create();
        var controller = PlayerBusinessTestContext.Attach(CreatePayController(db, handler), db, User, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.PayChannel == "google").Where(row => row.OrderId == id).ExecuteCommand();
        var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();

        async Task Callback()
        {
            using var peer = db.MainDb.CopyNew();
            var service = new GamePlayerOrderPaymentService(peer, TimeProvider.System);
            var fact = new GamePlayerOrderPaymentFact
            {
                Channel = "google", ProviderTransactionId = "provider-" + id, OutTradeNo = id,
                SourcePackageId = OwnPackage, Currency = "CNY", AmountMinor = 650
            };
            var outcome = await service.ConfirmPaidAsync(order.ApplicationId, order.Environment, fact);
            Assert.Equal(callbackFirst ? ChannelTransactionResult.Confirmed : ChannelTransactionResult.Duplicate, outcome.Result);
        }

        var verifier = new ReceiptVerifier { BeforeReturn = callbackFirst ? Callback : null };
        var verified = await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, verifier);
        Assert.Equal(0, verified.Data!.Rcode);
        if (!callbackFirst)
        {
            await Callback();
        }

        await CallbackGameServerHandler.CreateDispatcher(db, handler).DeliverAsync(order.Id);
        Assert.Equal(1, handler.GameServer.GrantCalls);
        Assert.Equal(ChannelTransactionResult.Confirmed, db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().Single().Result);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().Single().Status);
    }

    [Fact]
    public async Task RoundFour_ReportAfterVerifyPreservesAuthoritativeMoney()
    {
        using var db = Graph();
        var controller = Pay(db, db.TestApplication.Id, OwnPackage);
        var id = SeedReceiptOrder(db, OwnPackage);
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Currency == "USD").Where(row => row.OrderId == id).ExecuteCommand();
        var receipt = GamePayVerifyResponse.Succeeded("trade", "9001", "{}");
        receipt.PaidAmount = 6.50m;
        receipt.Currency = "USD";
        Assert.Equal(0, (await controller.Verify(new GamePlayerOrderVerifyRequest { UserId = User, PackageId = OwnPackage, OrderId = id }, new ReceiptVerifier { Result = receipt })).Data!.Rcode);
        Assert.NotEqual(0, Code(await controller.Report(new GamePlayerOrderReportRequest
        {
            UserId = User, PackageId = OwnPackage, OrderId = id,
            PayChannel = 7, ProductId = "9001", RealMoney = 2, Currency = "EUR"
        })));
        var order = db.MainDb.Queryable<GamePlayerOrderEntity>().Single();
        Assert.Equal("USD", order.Currency);
        Assert.Equal(650u, order.Amount);
        Assert.Null(order.RealMoney);
        Assert.Equal(650, db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().Single().AmountMinor);
    }
}