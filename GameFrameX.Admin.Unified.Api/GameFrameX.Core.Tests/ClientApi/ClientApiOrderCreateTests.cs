using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Client.Api.Integrations.Payment.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Google.Option;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiOrderCreateTests
{
    [Fact]
    public async Task GameOrder_Create_U2CandidateIsRejectedBeforeGameServerOrPersistence()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001, isSandbox: true);
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = CreateController(db, new TestPaymentChannelFactory(), handler);
            CommerceTestContext.Attach(controller, db);

            var result = await controller.Create(new CreateGameOrderEntityRequest { PackageId = CommerceTestContext.PackageId, RoleId = 3001, AreaId = 2001, Sku = 100003 });

            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Empty(handler.RequestPaths);
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task GameOrder_Create_PersistsTrustedOrderWhenPaymentChannelSucceeds()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001);
            var factory = new TestPaymentChannelFactory(new TestPaymentChannelHandler("testpay"));
            var controller = CreateController(db, factory);
            CommerceTestContext.Attach(controller, db);
            controller.HttpContext.Items[GameFrameX.Client.Api.Integrations.Payment.PaymentOptionSettingProvider.BoundVersion] = 991L;

            var result = await controller.Create(new CreateGameOrderEntityRequest
            {
                PackageId = CommerceTestContext.PackageId,
                RoleId = 3001,
                AreaId = 2001,
                PayChannel = "testpay",
                Platform = "ios",
                Channel = "official",
                Sku = 9001,
                Country = "CNY",
                ClientIp = "127.0.0.1",
            });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            var saved = await db.MainDb.Queryable<GameOrderEntity>().FirstAsync(u => u.PlayerId == "3001");
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal("provider-order-1", data.GetProperty("OrderId").GetString());
            Assert.Equal(OrderStatusEnum.Unpaid, saved.Status);
            Assert.Equal(650u, saved.Amount);
            Assert.Equal(991L, saved.PaymentConfigVersionId);
            Assert.Equal(saved.Id.ToString(), saved.OrderId);
        }
    }

    [Fact]
    public async Task GameOrder_Create_SkipsPaymentOrderWhenGameServerReturnsNoPaymentRequired()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001);
            var gameServer = new ClientApiRecordingHttpHandler();
            const string path = "/game/api/req_player_create_order";
            gameServer.SetJson(path, HttpJsonResultData<string>.Success("{\"IsNeedPay\":false}").ToString());
            var controller = CreateController(db, new TestPaymentChannelFactory(), gameServer);
            CommerceTestContext.Attach(controller, db);

            var result = await controller.Create(new CreateGameOrderEntityRequest { PackageId = CommerceTestContext.PackageId, RoleId = 3001, AreaId = 2001, Sku = 9001 });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.False(ClientApiResultReader.Data(root).GetProperty("IsNeedPay").GetBoolean());
            Assert.Equal(path, Assert.Single(gameServer.RequestPaths));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task GameOrder_Create_ValidatesAreaWithoutLegacyAppContext()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new TestPaymentChannelFactory(new TestPaymentChannelHandler("testpay")));
            CommerceTestContext.Attach(controller, db);

            var result = await controller.Create(new CreateGameOrderEntityRequest
            {
                PackageId = CommerceTestContext.PackageId,
                RoleId = 3001,
                AreaId = 2001,
                PayChannel = "testpay",
                Platform = "ios",
                Channel = "official",
                Sku = 9001,
                Country = "CNY",
                ClientIp = "127.0.0.1",
            });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AreaErrorCode.AreaNotFound, ClientApiResultReader.Code(root));
            Assert.Equal("区服不存在", ClientApiResultReader.Message(root));
        }
    }

    [Fact]
    public async Task GameOrder_Create_RejectsUnsupportedPayChannel()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001);
            var controller = CreateController(db, new TestPaymentChannelFactory());
            CommerceTestContext.Attach(controller, db);

            var result = await controller.Create(new CreateGameOrderEntityRequest
            {
                PackageId = CommerceTestContext.PackageId,
                RoleId = 3001,
                AreaId = 2001,
                PayChannel = "unknown",
                Platform = "ios",
                Channel = "official",
                Sku = 9001,
                Country = "CNY",
                ClientIp = "127.0.0.1",
            });

            var root = ClientApiResultReader.Read(result);
            var orderCount = await db.MainDb.Queryable<GameOrderEntity>().CountAsync();
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(root));
            Assert.Equal("不支持的支付渠道", ClientApiResultReader.Message(root));
            Assert.Equal(0, orderCount);
        }
    }

    [Fact]
    public async Task Create_RejectsForeignRoleAndPackageBeforeGameServerRequest()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001);
            db.SeedApplication(8_000_000_002, "order-other");
            db.SeedAreaClassify(20, 8_000_000_002);
            db.SeedArea(2002, 20);
            db.SeedRole(3002, 1001, 2002);
            db.SeedPackage(7002, "order.other", 8_000_000_002);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = CreateController(db, new TestPaymentChannelFactory(new TestPaymentChannelHandler("testpay")), handler);
            CommerceTestContext.Attach(controller, db);
            var request = new CreateGameOrderEntityRequest { PackageId = CommerceTestContext.PackageId, AreaId = 2001, RoleId = 3002, PayChannel = "testpay", Sku = 9001 };
            Assert.Equal(70200003, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.Create(request))));
            request.RoleId = 3001;
            // 跨应用分包按包身份不成立拒绝，不再回落为请求头/Items 取包。
            request.PackageId = 7002;
            var foreign = ClientApiResultReader.Read(await controller.Create(request));
            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(foreign));
            Assert.Empty(handler.RequestPaths);
            Assert.Empty(db.MainDb.Queryable<GameOrderEntity>().ToList());
        }
    }

    private static GameOrderController CreateController(ClientApiTestDb db, IPaymentChannelFactory factory, ClientApiRecordingHttpHandler? handler = null)
    {
        db.InitBusinessTables(typeof(GameAreaEntity), typeof(GameRoleEntity), typeof(GameOrderEntity));
        return new GameOrderController(
            db.Repository<GameOrderEntity>(),
            FakeOptionsProvider.WithAreaPolicy(false),
            db.Repository<GameRoleEntity>(),
            new HttpClient(handler ?? ClientApiRecordingHttpHandler.WithGameServerDefaults(), false),
            new GameOrderShipService(db.MainDb, new ClientApiTestHttpClientFactory(ClientApiRecordingHttpHandler.WithGameServerDefaults())),
            factory,
            new TestGooglePubSubPushAuthenticator(),
            new TestGooglePlayPurchaseService());
    }

    private sealed class TestPaymentChannelFactory : IPaymentChannelFactory
    {
        private readonly Dictionary<string, IPaymentChannelHandler> _handlers;
        private readonly Dictionary<string, IPaymentOptionSetting> _settings;

        public TestPaymentChannelFactory(params IPaymentChannelHandler[] handlers)
        {
            _handlers = handlers.ToDictionary(handler => handler.ChannelName, StringComparer.OrdinalIgnoreCase);
            _settings = handlers.ToDictionary(handler => handler.ChannelName, _ => (IPaymentOptionSetting)new TestPaymentOptionSetting(), StringComparer.OrdinalIgnoreCase);
        }

        public IPaymentChannelHandler GetHandler(string channelName)
        {
            _handlers.TryGetValue(channelName, out var handler);
#pragma warning disable CS8603 // 测试桩：未注册渠道返回 null，与接口契约 string? 语义一致
            return handler;
#pragma warning restore CS8603
        }

        public bool IsSupported(string channelName)
        {
            return _handlers.ContainsKey(channelName);
        }

        public IEnumerable<string> GetSupportedChannels()
        {
            return _handlers.Keys;
        }

        public IPaymentOptionSetting GetOptionSetting(string channelName)
        {
            _settings.TryGetValue(channelName, out var setting);
#pragma warning disable CS8603 // 测试桩：未配置渠道返回 null，与接口契约 string? 语义一致
            return setting;
#pragma warning restore CS8603
        }

        public IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName)
        {
            var setting = GetOptionSetting(channelName);
            return setting == null ? Array.Empty<IPaymentOptionSetting>() : new[] { setting, };
        }
    }

    private sealed class TestPaymentChannelHandler : IPaymentChannelHandler
    {
        public TestPaymentChannelHandler(string channelName)
        {
            ChannelName = channelName;
        }

        public string ChannelName { get; }

        public Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGameOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
        {
            return Task.FromResult(PaymentChannelCreateOrderResponse.Success(
                                       new GameOrderBase
                                       {
                                           Id = entity.Id,
                                           PlayerId = entity.PlayerId,
                                           AccountId = entity.AccountId,
                                           AreaId = entity.AreaId,
                                           Sku = entity.Sku,
                                           OrderId = "provider-order-1",
                                           Country = entity.Country,
                                           ClientIp = entity.ClientIp,
                                           IsSandbox = entity.IsSandbox,
                                           Amount = entity.Amount,
                                       },
                                       new TestPaymentCreateOrderResponse
                                       {
                                           IsNeedPay = true,
                                           Sku = entity.Sku,
                                           PlayerId = entity.PlayerId,
                                           OrderId = "provider-order-1",
                                       }));
        }

        public Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGameOrderBase entity, GameFrameX.Payment.Abstract.Interface.ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class TestPaymentCreateOrderResponse : BaseCreateOrderResponse
    {
    }

    private sealed class TestPaymentOptionSetting : IPaymentOptionSetting
    {
    }

    private sealed class TestGooglePubSubPushAuthenticator : IGooglePubSubPushAuthenticator
    {
        public Task<bool> ValidateAsync(string authorizationHeader, IReadOnlyCollection<GooglePaymentOptionSetting> settings)
        {
            return Task.FromResult(false);
        }
    }

    private sealed class TestGooglePlayPurchaseService : IGooglePlayPurchaseService
    {
        public Task<GooglePlayPurchaseVerificationResponse> VerifyPurchaseAsync(IReadOnlyCollection<GooglePaymentOptionSetting> settings, string packageName, string productId, string purchaseToken)
        {
#pragma warning disable CS8625 // 测试桩：模拟验证未命中，返回 null 结果
            return Task.FromResult<GooglePlayPurchaseVerificationResponse>(null);
#pragma warning restore CS8625
        }

        public Task<bool> AcknowledgePurchaseAsync(GooglePaymentOptionSetting setting, string packageName, string productId, string purchaseToken, string? developerPayload = null)
        {
            return Task.FromResult(false);
        }
    }
}
