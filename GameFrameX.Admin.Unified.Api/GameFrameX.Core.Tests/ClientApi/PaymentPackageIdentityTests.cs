using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.Auth;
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
    public async Task Register_WritesSessionPackageBoundToRequestBody()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
            var controller = new GameAccountController(db.Repository<GameUserEntity>(),
                new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
                new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(),
                new GameUserPasswordService());
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.Register));

            var result = await controller.Register(new GameAccountGuestRegisterRequest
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
    public async Task Register_WithoutPackage_IsRejectedByPackageIdentityCode()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
            var controller = new GameAccountController(db.Repository<GameUserEntity>(),
                new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
                new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(),
                new GameUserPasswordService());
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.Register));

            var result = await controller.Register(new GameAccountGuestRegisterRequest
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
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var result = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
        }
    }

    [Fact]
    public async Task DirectOrder_WithoutPackage_IsRejectedByPackageIdentityCode()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = 0;

            var root = ClientApiResultReader.Read(await controller.Create(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task DirectOrder_WithDisabledPackageOfSameApplication_IsRejected()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var disabled = db.SeedPackage(CommerceTestContext.PackageId + 1, "purchase.fixture.second");
            disabled.IsEnabled = false;
            await db.MainDb.Updateable(disabled).ExecuteCommandAsync();
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = CommerceTestContext.PackageId + 1;

            var root = ClientApiResultReader.Read(await controller.Create(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task DirectOrder_WithForeignApplicationPackage_IsRejected()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.SeedPackage(7002, "purchase.other", 8_000_000_002);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id);
            request.PackageId = 7002;

            var root = ClientApiResultReader.Read(await controller.Create(request));

            Assert.Equal((int)PaymentErrorCode.PackageIdentityRequired, ClientApiResultReader.Code(root));
        }
    }

}
