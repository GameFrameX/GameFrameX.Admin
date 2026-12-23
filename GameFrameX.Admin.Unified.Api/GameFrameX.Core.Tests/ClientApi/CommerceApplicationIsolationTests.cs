using GameFrameX.Core.Extension.Cache;
using System.Text;
using System.Text.Json;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Filter;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Globalization;
using GameFrameX.Client.Api.GameUserPay;
using GameFrameX.Client.Api.GameUserPay.Dto;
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
    public async Task SharedPlayer_PayCreateQueryVerifyReport_AreIsolated_AndReplayDoesNotVerifyAgain()
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, verifier, db.TestApplication.Id, OwnPackage);
            var b = Pay(db, verifier, OtherApplication, ForeignPackage);
            var first = Data(await a.Create(CreateRequest(OwnPackage)));
            var second = Data(await b.Create(CreateRequest(ForeignPackage)));
            var id = first.GetProperty("OrderId").GetString()!;
            var bId = second.GetProperty("OrderId").GetString()!;
            var aOrder = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == id);
            var bOrder = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == bId);
            Assert.Equal(db.TestApplication.Id, aOrder.ApplicationId);
            Assert.Equal(2001, aOrder.AreaId);
            Assert.Equal("3001", aOrder.PlayerId);
            Assert.Equal(OtherApplication, bOrder.ApplicationId);
            Assert.Equal(2002, bOrder.AreaId);
            Assert.Equal("3002", bOrder.PlayerId);
            Assert.Equal(60, Data(await b.Verify(new() { UserId = User, PackageId = ForeignPackage, OrderId = id })).GetProperty("Rcode").GetInt32());
            Assert.NotEqual(id, Data(await b.Query(new() { UserId = User, PackageId = ForeignPackage, OrderId = id })).GetProperty("OrderId").GetString());
            Assert.NotEqual(0, Code(await b.Report(new() { UserId = User, PackageId = ForeignPackage, OrderId = id, PayChannel = 7, ProductId = "gold", RealMoney = 1 })));
            Assert.Equal(OrderStatusEnum.Unpaid, db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == id).Status);
            Assert.Equal(0, Data(await a.Verify(new() { UserId = User, PackageId = OwnPackage, OrderId = id })).GetProperty("Rcode").GetInt32());
            Assert.Equal(0, Data(await a.Verify(new() { UserId = User, PackageId = OwnPackage, OrderId = id })).GetProperty("Rcode").GetInt32());
            Assert.Equal(1, verifier.Calls);
            Assert.NotEqual(0, Code(await a.Report(new() { UserId = User, PackageId = OwnPackage, OrderId = id, ProductId = "gold", RealMoney = 650 })));
            Assert.Equal(0, Code(await a.Report(new() { UserId = User, PackageId = OwnPackage, OrderId = id, PayChannel = 7, ProductId = "gold", RealMoney = 650, Currency = "CNY" })));
            Assert.True(Data(await a.Query(new() { UserId = User, PackageId = OwnPackage, OrderId = id })).GetProperty("Paid").GetBoolean());
            Assert.Equal(OrderStatusEnum.Unpaid, db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == bId).Status);
        }
    }

    [Fact]
    public async Task Pay_AppleTransactionConflict_DoesNotDiscloseForeignOrder_OrVerifyReceipt()
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, verifier, db.TestApplication.Id, OwnPackage);
            var b = Pay(db, verifier, OtherApplication, ForeignPackage);
            var ownId = Data(await a.Create(CreateRequest(OwnPackage))).GetProperty("OrderId").GetString()!;
            var foreignId = Data(await b.Create(CreateRequest(ForeignPackage))).GetProperty("OrderId").GetString()!;
            db.MainDb.Updateable<GameOrderEntity>()
                .SetColumns(x => x.ProviderTransactionId == "foreign-apple-transaction")
                .Where(x => x.OrderId == foreignId).ExecuteCommand();
            var root = ClientApiResultReader.Read(await a.Verify(new() { UserId = User, PackageId = OwnPackage, OrderId = ownId, PayChannel = 100, TransactionId = "foreign-apple-transaction" }));
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(root));
            Assert.DoesNotContain(foreignId, ClientApiResultReader.Message(root));
            Assert.DoesNotContain("foreign-apple-transaction", ClientApiResultReader.Message(root));
            Assert.Equal(0, verifier.Calls);
            Assert.Equal(OrderStatusEnum.Unpaid, db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == ownId).Status);
        }
    }

    [Fact]
    public async Task LegacyPay_RequiresUniqueRealRole_AndAuthenticatedApplication()
    {
        using (var db = Graph())
        {
            var pay = Pay(db, new ReceiptVerifier(), db.TestApplication.Id, OwnPackage);
            db.SeedRole(3003, User, 2001);
            var ambiguous = await pay.Create(CreateRequest(OwnPackage));
            Assert.Equal((int)GameFrameX.Core.Enum.Errors.PaymentErrorCode.PaymentEnvironmentMismatch, Code(ambiguous));
            Assert.Empty(db.MainDb.Queryable<GameOrderEntity>().ToList());
            pay.HttpContext.Items.Remove(ApplicationRuntimeResolver.VerifiedSignatureKeyItem);
            var missing = await Assert.ThrowsAsync<BadHttpRequestException>(() => pay.Create(CreateRequest(OwnPackage)));
            Assert.Equal(403, missing.StatusCode);
            Assert.Empty(db.MainDb.Queryable<GameOrderEntity>().ToList());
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
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var a = Shop(db, handler, db.TestApplication.Id, 6001);
            var b = Shop(db, handler, OtherApplication, 6002);
            Assert.Equal(5001, Data(await a.Get(new GameWebShopListRequest { PackageId = OwnPackage }))[0].GetProperty("Id").GetInt64());
            Assert.Equal(5002, Data(await b.Get(new GameWebShopListRequest { PackageId = ForeignPackage }))[0].GetProperty("Id").GetInt64());
            Assert.NotEqual(0, Code(await b.Buy(new() { PackageId = ForeignPackage, Id = 5001, AreaId = 2002, RoleId = 3002, Type = "alipay" })));
            Assert.Empty(handler.RequestPaths);
            db.MainDb.Updateable<GameGoodsEntity>().SetColumns(x => x.ApplicationId == OtherApplication).Where(x => x.Id == 11).ExecuteCommand();
            Assert.NotEqual(0, Code(await a.Buy(new() { PackageId = OwnPackage, Id = 5001, AreaId = 2001, RoleId = 3001, Type = "alipay" })));
            Assert.Empty(handler.RequestPaths);
            Assert.Empty(db.MainDb.Queryable<GameOrderEntity>().ToList());
            db.MainDb.Updateable<GameGoodsEntity>().SetColumns(x => x.ApplicationId == db.TestApplication.Id).Where(x => x.Id == 11).ExecuteCommand();
            var bought = await a.Buy(new() { PackageId = OwnPackage, Id = 5001, AreaId = 2001, RoleId = 3001, Type = "alipay" });
            Assert.Equal(0, Code(bought));
            var orderId = Data(bought).GetProperty("OrderId").GetString()!;
            Assert.Equal(db.TestApplication.Id, db.MainDb.Queryable<GameOrderEntity>().Single().ApplicationId);
            Assert.NotEqual(0, Code(await b.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.NotEqual(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.Equal(0, handler.Count("/game/api/post_mail"));
            Assert.Equal(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-a"))));
            Assert.Equal(0, Code(await a.NotifyWebShop(Notify(orderId, "secret-a"))));
            Assert.Equal(1, handler.Count("/game/api/post_mail"));
            Assert.Equal(OrderStatusEnum.Shipped, db.MainDb.Queryable<GameOrderEntity>().Single().Status);
            Assert.Equal(650, db.MainDb.Queryable<GameRoleEntity>().Single(x => x.Id == 3001).AllRecharge);
            Assert.Equal(0, db.MainDb.Queryable<GameRoleEntity>().Single(x => x.Id == 3002).AllRecharge);
            Assert.NotEqual(0, Code(await b.NotifyWebShop(Notify(orderId, "secret-b"))));
            Assert.Equal(1, handler.Count("/game/api/post_mail"));
        }
    }

    [Fact]
    public async Task Redeem_RejectsForeignCodeRoleAndChannel_BeforeDispatch_AndRecordsOwnReward()
    {
        using (var db = Graph())
        {
            db.InitBusinessTables(typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameRedeemCodeChannelEntity), typeof(GameRedeemCodeChannelRoleUsageEntity));
            db.SeedRedeemCode(4001, "OWN", 2001, "[]");
            db.SeedRedeemCode(4002, "OTHER", 2002, "[]");
            db.SeedChannel(5001, "foreign-channel", applicationId: OtherApplication);
            db.SeedRedeemCode(4003, "WRONG-CHANNEL", 2001, "[]", channelId: 5001);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = new GameRedeemCodeController(db.Repository<GameRedeemCodeEntity>(), db.Repository<GameRedeemCodeUseRecordEntity>(), db.Repository<GameRedeemCodeChannelEntity>(), db.Repository<GameRedeemCodeChannelRoleUsageEntity>(), db.Repository<GameAreaEntity>(), new HttpClient(handler));
            PlayerBusinessTestContext.Attach(controller, db, User, packageId: OwnPackage);
            Assert.NotEqual(0, Code(await controller.Consume(new() { PackageId = OwnPackage, AreaId = 2001, RoleId = 3001, Code = "OTHER" })));
            Assert.NotEqual(0, Code(await controller.Consume(new() { PackageId = OwnPackage, AreaId = 2001, RoleId = 3002, Code = "OWN" })));
            Assert.NotEqual(0, Code(await controller.Consume(new() { PackageId = OwnPackage, AreaId = 2001, RoleId = 3001, Code = "WRONG-CHANNEL" })));
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Consume(new() { PackageId = OwnPackage, AreaId = 2002, RoleId = 3002, Code = "OTHER" }));
            Assert.Empty(handler.RequestPaths);
            Assert.Equal(0, Code(await controller.Consume(new() { PackageId = OwnPackage, AreaId = 2001, RoleId = 3001, Code = "OWN" })));
            Assert.NotEqual(0, Code(await controller.Consume(new() { PackageId = OwnPackage, AreaId = 2001, RoleId = 3001, Code = "OWN" })));
            Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
            Assert.Equal(1, db.MainDb.Queryable<GameRedeemCodeEntity>().Single(x => x.Code == "OWN").UsedCount);
            Assert.Equal(0, db.MainDb.Queryable<GameRedeemCodeEntity>().Single(x => x.Code == "OTHER").UsedCount);
            var record = db.MainDb.Queryable<GameRedeemCodeUseRecordEntity>().Single();
            Assert.Equal(2001, record.AreaId);
            Assert.Equal(3001, record.PlayerId);
        }
    }

    [Fact]
    public async Task SignedHttp_PlayerPayment_LegalReceiptLoopAndForeignApplicationRejection() =>
        await RunSignedPaymentAsync(false);

    [Fact]
    public async Task SignedHttp_CorrectPackageWithForeignToken_RejectsBeforeVerification() =>
        await RunSignedPaymentAsync(true);

    private static async Task RunSignedPaymentAsync(bool foreignTokenOnly)
    {
        using (var db = Graph())
        {
            var verifier = new ReceiptVerifier();
            var a = Pay(db, verifier, db.TestApplication.Id, OwnPackage);
            var b = Pay(db, verifier, OtherApplication, ForeignPackage);
            using (var host = await PaymentHost(db, verifier))
            {
                using (var client = host.GetTestClient())
                {
                    var Send = SignedSender(db, client, "GameUserPay");
                    var created = await Send("Create", CreateRequest(OwnPackage), db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(200, created.Status);
                    Assert.Equal(0, ClientApiResultReader.Code(created.Root));
                    var orderId = ClientApiResultReader.Data(created.Root).GetProperty("orderId").GetString()!;
                    if (foreignTokenOnly)
                    {
                        var denied = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId },
                            db.TestApplication.Id, b.Request.Headers.Authorization.ToString());
                        Assert.Equal(403, denied.Status);
                        Assert.Equal(0, verifier.Calls);
                        var unchanged = db.MainDb.Queryable<GameOrderEntity>().Single();
                        Assert.Equal(orderId, unchanged.OrderId);
                        Assert.Equal(OrderStatusEnum.Unpaid, unchanged.Status);
                        return;
                    }
                    var wrongIdentity = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, OtherApplication, a.Request.Headers.Authorization.ToString());
                    // 请求分包不属于签名应用：包身份不成立，按统一错误码拒绝。
                    Assert.Equal(200, wrongIdentity.Status);
                    Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(wrongIdentity.Root));
                    var foreign = await Send("Verify", new { UserId = User, PackageId = ForeignPackage, OrderId = orderId }, OtherApplication, b.Request.Headers.Authorization.ToString());
                    Assert.Equal(60, ClientApiResultReader.Data(foreign.Root).GetProperty("rcode").GetInt32());
                    var verified = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Data(verified.Root).GetProperty("rcode").GetInt32());
                    var replay = await Send("Verify", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Data(replay.Root).GetProperty("rcode").GetInt32());
                    Assert.Equal(1, verifier.Calls);
                    var query = await Send("Query", new { UserId = User, PackageId = OwnPackage, OrderId = orderId }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.True(ClientApiResultReader.Data(query.Root).GetProperty("paid").GetBoolean());
                    var report = await Send("Report", new { UserId = User, PackageId = OwnPackage, OrderId = orderId, PayChannel = 7, RealMoney = 650, ProductId = "gold", Currency = "CNY" }, db.TestApplication.Id, a.Request.Headers.Authorization.ToString());
                    Assert.Equal(0, ClientApiResultReader.Code(report.Root));
                    Assert.Equal(db.TestApplication.Id, db.MainDb.Queryable<GameOrderEntity>().Single().ApplicationId);
                    Assert.Equal(650, db.MainDb.Queryable<GameOrderEntity>().Single().RealMoney);
                }
            }
        }
    }

    private static async Task<IHost> PaymentHost(ClientApiTestDb db, ReceiptVerifier verifier,
        GameFrameX.Client.Api.GamePurchaseOrder.GamePurchaseOrderController? purchase = null)
    {
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        return await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(services =>
            {
                services.AddSingleton<global::SqlSugar.ISqlSugarClient>(db.MainDb);
                services.AddSingleton(db.Repository<GameOrderEntity>());
                services.AddSingleton<IClientApiOptionsProvider>(new FakeOptionsProvider());
                services.AddSingleton<IPayReceiptVerifier>(verifier);
                services.AddSingleton(issuer);
                services.AddSingleton(new ApplicationRuntimeResolver(db.MainDb));
                services.AddSingleton(new ApplicationPlayerProfileService(db.MainDb));
                services.AddSingleton<ISignatureKeyResolver>(new SignatureKeyResolver(db.MainDb));
                services.AddSingleton<ICache>(new MemoryCacheService());
                services.Configure<SignatureValidationOptions>(options => options.IsEnabled = true);
                services.Configure<ProtoVersionOptions>(_ => { });
                services.AddControllers(options => options.Filters.Add<ApplicationRuntimeRejectionFilter>())
                    .AddApplicationPart(typeof(GameUserPayController).Assembly).AddControllersAsServices();
                if (purchase != null) { services.AddSingleton(purchase); }
            });
            web.Configure(app =>
            {
                app.UseRouting();
                app.UseMiddleware<ProtoVersionMiddleware>();
                app.UseMiddleware<SignatureValidationMiddleware>();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
            });
        }).StartAsync();
    }

    private static Func<string, object, long, string, Task<HttpResult>> SignedSender(ClientApiTestDb db, HttpClient client, string controller)
    {
        long messageId = 0;
        async Task<HttpResult> Send(string action, object body, long app, string bearer)
        {
            var path = "/api/" + controller + "/" + action;
            var json = JsonHelper.Serialize(body);
            var bytes = Encoding.UTF8.GetBytes(json);
            var kid = "player-test-" + app;
            var key = db.MainDb.Queryable<AppSignatureKeyEntity>().Single(x => x.Kid == kid);
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var mid = (++messageId).ToString(CultureInfo.InvariantCulture);
            var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", kid, timestamp, mid, bytes);
            var signature = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key.Secret), message));
            using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") })
            {
                request.Headers.Add(ProtoVersionMiddleware.ProtoVersionHeader, "1");
                request.Headers.Add(SignatureValidationMiddleware.ColaSignatureHeader, $"v2;{kid};{timestamp};{mid};{signature}");
                if (bearer.Length > 0) { request.Headers.Add("Authorization", bearer); }
                using (var response = await client.SendAsync(request))
                {
                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                    {
                        return new HttpResult((int)response.StatusCode, document.RootElement.Clone());
                    }
                }
            }
        }
        return Send;
    }

    [Theory]
    [InlineData("package", 70400007)]
    [InlineData("disabled", 70400008)]
    [InlineData("inherit", 70400009)]
    [InlineData("role", 70400010)]
    [InlineData("replay", 70400012)]
    [InlineData("area", 70200003)]
    [InlineData("anonymous", 70200002)]
    public async Task PaymentDecision_SignedCreate(string scenario, int expected)
    {
        Assert.Equal(70400011, (int)PaymentErrorCode.PaymentMerchantMismatch);
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var purchase = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create(playerId: scenario == "role" ? "3003" : "3001",
                areaId: scenario == "area" ? "2002" : "2001");
            if (scenario == "package") { request.PackageId = 0; }
            if (scenario is "disabled" or "inherit")
            {
                var mode = scenario == "disabled" ? InheritanceModeEnum.Disable : InheritanceModeEnum.Inherit;
                db.MainDb.Updateable<GameFrameX.Entity.Business.Game.App.GameAppPackageEntity>()
                    .SetColumns(x => x.PlatformInheritanceMode == mode).Where(x => x.Id == CommerceTestContext.PackageId).ExecuteCommand();
            }
            if (scenario == "replay")
            {
                PurchaseOrderTestContext.OrderIdOf(await purchase.CreateOrder(request));
                db.SeedPackage(8003, "purchase.other");
                PlayerBusinessTestContext.Attach(purchase, db, PurchaseOrderTestContext.UserId, packageId: 8003);
                request.PackageId = 8003;
            }

            var bearer = scenario == "anonymous" ? "" : purchase.Request.Headers.Authorization.ToString();
            using (var host = await PaymentHost(db, new ReceiptVerifier(), purchase))
            {
                using (var client = host.GetTestClient())
                {
                    var send = SignedSender(db, client, "GamePurchaseOrder");
                    var response = await send("CreateOrder", request, db.TestApplication.Id, bearer);
                    Assert.Equal(scenario == "anonymous" ? 403 : 200, response.Status);
                    Assert.Equal(expected, ClientApiResultReader.Code(response.Root));
                    Assert.Equal(scenario == "replay" ? 1 : 0, db.MainDb.Queryable<GamePurchaseOrderEntity>().Count());
                }
            }
        }
    }

    private static ClientApiTestDb Graph()
    {
        var db = new ClientApiTestDb();
        db.SeedApplication(OtherApplication, "commerce-other");
        db.SeedAreaClassify(10);
        db.SeedAreaClassify(20, OtherApplication);
        db.SeedArea(2001, 10);
        db.SeedArea(2002, 20);
        db.SeedRole(3001, User, 2001);
        db.SeedRole(3002, User, 2002);
        db.SeedPackage(6001, "commerce.a");
        db.SeedPackage(6002, "commerce.b", OtherApplication);
        db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
        GameFrameX.Core.Tests.GameApi.GameUserPayTests.SeedVersions(db.MainDb, db.TestApplication.Id, OwnPackage);
        GameFrameX.Core.Tests.GameApi.GameUserPayTests.SeedVersions(db.MainDb, OtherApplication, ForeignPackage);
        db.InitBusinessTables(typeof(GameOrderEntity), typeof(GameWebShopEntity), typeof(GameWebShopOrderEntity), typeof(GameGoodsEntity), typeof(SystemConfigEntity));
        return db;
    }

    private static GameUserPayController Pay(ClientApiTestDb db, ReceiptVerifier verifier, long app, long package) =>
        PlayerBusinessTestContext.Attach(new GameUserPayController(db.Repository<GameOrderEntity>(), new FakeOptionsProvider(), verifier), db, User, app, package);

    private static GameWebShopController Shop(ClientApiTestDb db, ClientApiRecordingHttpHandler handler, long app, long package)
    {
        var result = PlayerBusinessTestContext.Attach(new GameWebShopController(new HttpClient(handler), db.Repository<GameWebShopEntity>(), db.Repository<GameRoleEntity>(), db.Repository<GameAreaEntity>(), db.Repository<GameWebShopOrderEntity>(), db.Repository<GameOrderEntity>(), db.Repository<SystemConfigEntity>()), db, User, app, package);
        result.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = package;
        return result;
    }

    private static GameUserPayCreateRequest CreateRequest(long packageId) => new() { UserId = User, PackageId = packageId, Sku = "gold", Amount = 650, Country = "CN", PayChannel = 7, Platform = 1 };
    private static global::System.Text.Json.JsonElement Data<T>(T result) => ClientApiResultReader.Data(ClientApiResultReader.Read(result!));
    private static int Code<T>(T result) => ClientApiResultReader.Code(ClientApiResultReader.Read(result!));
    private static string WebConfig(string key) => JsonHelper.Serialize(new GameWebConfig { Sign = key, Pid = "1001", Type = "alipay", NotifyUrl = "https://client.example.test", ReturnUrl = "https://client.example.test/return", WebShopTitle = "Gift", WebShopSubTitle = "Gift", WebShopContent = "Gift" });

    private static GameWebShopEntityBuyNotifyRequest Notify(string orderId, string key)
    {
        var result = new GameWebShopEntityBuyNotifyRequest { Pid = 1001, TradeNo = "provider-" + orderId, OutTradeNo = orderId, Type = "alipay", Name = "Shop", Money = 6.50m, TradeStatus = "TRADE_SUCCESS", Param = "{}", SignType = "MD5" };
        result.Sign = GameWebShopController.CreateMd5Sign(new() { ["pid"] = "1001", ["trade_no"] = result.TradeNo, ["out_trade_no"] = orderId, ["type"] = result.Type, ["name"] = result.Name, ["money"] = result.Money.ToString(CultureInfo.InvariantCulture), ["trade_status"] = result.TradeStatus, ["param"] = result.Param }, key);
        return result;
    }

    private sealed class ReceiptVerifier : IPayReceiptVerifier
    {
        public int Calls { get; private set; }
        public Task<GamePayVerifyResponse> VerifyAsync(GameOrderEntity order, GameUserPayVerifyRequest request)
        {
            Calls++;
            return Task.FromResult(GamePayVerifyResponse.Succeeded("provider-" + order.OrderId, "gold", "{}"));
        }
    }
}
