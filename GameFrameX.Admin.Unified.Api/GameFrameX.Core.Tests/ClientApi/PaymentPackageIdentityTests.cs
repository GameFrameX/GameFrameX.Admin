using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.GameUserPay;
using GameFrameX.Client.Api.GameUserPay.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 可信包身份契约：分包只从签名覆盖的请求体读取，必须属于已验签应用，要求登录的接口还须匹配会话绑定分包；
/// 旧请求头与查询参数不再生效，缺分包按统一错误码 <see cref="PaymentErrorCode.PackageIdentityRequired"/> 拒绝。
/// </summary>
public sealed class PaymentPackageIdentityTests
{
    [Fact]
    public async Task Login_WritesSessionPackageBoundToRequestBody()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
            db.SeedUser(1001, "guest-c108", "right-password");
            var controller = new GameUserController(db.Repository<GameUserEntity>(),
                new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
                new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(),
                new GameUserPasswordService());
            ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Login));

            var result = await controller.Login(new LoginGameUserEntityRequest
            {
                UserName = "guest-c108",
                Password = "right-password",
                PackageId = CommerceTestContext.PackageId,
            });

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            var session = await db.MainDb.Queryable<SessionKeyEntity>().SingleAsync();
            Assert.Equal(CommerceTestContext.PackageId, session.PackageId);
        }
    }

    [Fact]
    public async Task Login_WithoutPackage_IsRejectedByPackageIdentityCode()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
            db.SeedUser(1001, "guest-c108", "right-password");
            var controller = new GameUserController(db.Repository<GameUserEntity>(),
                new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
                new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(),
                new GameUserPasswordService());
            ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Login));

            var result = await controller.Login(new LoginGameUserEntityRequest
            {
                UserName = "guest-c108",
                Password = "right-password",
            });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task DirectOrder_WithBodyPackage_Succeeds()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
        }
    }

    [Fact]
    public async Task DirectOrder_WithoutPackage_IsRejectedByPackageIdentityCode()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = 0;

            var root = ClientApiResultReader.Read(await controller.CreateOrder(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task DirectOrder_WithDisabledPackageOfSameApplication_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var disabled = db.SeedPackage(CommerceTestContext.PackageId + 1, "purchase.fixture.second");
            disabled.IsEnabled = false;
            await db.MainDb.Updateable(disabled).ExecuteCommandAsync();
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = CommerceTestContext.PackageId + 1;

            var root = ClientApiResultReader.Read(await controller.CreateOrder(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task DirectOrder_WithForeignApplicationPackage_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            db.SeedPackage(7002, "purchase.other", 8_000_000_002);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = 7002;

            var root = ClientApiResultReader.Read(await controller.CreateOrder(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task PayCreate_WithoutPackage_IsRejectedByPackageIdentityCode()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PayCreate_WithLegacyHeaderOnly_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);
            // 旧请求头不再生效：只带旧头不带请求体分包按缺字段拒绝。
            controller.HttpContext.Request.Headers["GameFrameX-Package-Id"] = CommerceTestContext.PackageId.ToString();

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PayCreate_WithBodyPackage_Succeeds()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                PackageId = CommerceTestContext.PackageId,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PayCreate_WithSessionWithoutPackageRecord_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);
            // 启用前登录的会话没有分包记录，不能下单。
            await db.MainDb.Updateable<SessionKeyEntity>().SetColumns(row => new SessionKeyEntity { PackageId = null }).ExecuteCommandAsync();

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                PackageId = CommerceTestContext.PackageId,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PayCreate_WithOtherPackageOfSameApplication_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);
            db.SeedPackage(CommerceTestContext.PackageId + 1, "pay.fixture.second");

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                PackageId = CommerceTestContext.PackageId + 1,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task PayCreate_WithForeignApplicationPackage_IsRejected()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);
            db.SeedApplication(8_000_000_002, "pay-other");
            db.SeedPackage(7002, "pay.other", 8_000_000_002);

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                PackageId = 7002,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task PayCreate_WithNonPositivePackage_IsRejected(long packageId)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = PayController(db);

            var root = ClientApiResultReader.Read(await controller.Create(new GameUserPayCreateRequest
            {
                UserId = 7001,
                PackageId = packageId,
                Sku = "sku.gold",
                PayChannel = 100,
                Platform = 1,
                Amount = 990,
                ClientIp = "127.0.0.1",
            }));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    private static GameUserPayController PayController(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameOrderEntity));
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
            { db.SeedPackage(CommerceTestContext.PackageId, "pay.fixture"); }
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(7101, 7001, 2001);
        db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
        GameFrameX.Core.Tests.GameApi.GameUserPayTests.SeedVersions(db.MainDb, db.TestApplication.Id);
        var controller = new GameUserPayController(db.Repository<GameOrderEntity>(), new FakeOptionsProvider(), new StubReceiptVerifier());
        PlayerBusinessTestContext.Attach(controller, db, 7001, packageId: CommerceTestContext.PackageId);
        return controller;
    }

    private sealed class StubReceiptVerifier : IPayReceiptVerifier
    {
        public Task<GamePayVerifyResponse> VerifyAsync(GameOrderEntity order, GameUserPayVerifyRequest request)
        {
            return Task.FromResult(GamePayVerifyResponse.Pending("pending"));
        }
    }
}
