using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiAccountEndpointTests
{
    [Fact]
    public async Task GameUser_Register_ReturnsPascalCaseAccessTokenAndPersistsActiveUser()
    {
        using var db = new ClientApiTestDb();
        var controller = CreateController(db);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Register));

        var result = await controller.Register(new GameUserGuestRegisterEntityRequest
        {
            UserName = "guest-c108",
            Password = "password",
            PackageId = CommerceTestContext.PackageId,
        });

        var root = ClientApiResultReader.Read(result);
        var data = ClientApiResultReader.Data(root);
        var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.UserName == "guest-c108");
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("AccessToken").GetString()));
        Assert.Equal("Guest", data.GetProperty("Provider").GetString());
        Assert.Equal(GameUserStatus.Active, saved.Status);
    }

    [Fact]
    public async Task GameUser_Register_RejectsDuplicateUserName()
    {
        using var db = new ClientApiTestDb();
        db.SeedUser(1001, "guest-c108");
        var controller = CreateController(db);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Register));

        var result = await controller.Register(new GameUserGuestRegisterEntityRequest
        {
            UserName = "guest-c108",
            Password = "password",
            PackageId = CommerceTestContext.PackageId,
        });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal((int)AccountErrorCode.AccountExists, ClientApiResultReader.Code(root));
        Assert.Equal("账号已存在", ClientApiResultReader.Message(root));
    }

    [Fact]
    public async Task GameUser_Login_RejectsWrongPassword()
    {
        using var db = new ClientApiTestDb();
        db.SeedUser(1001, "guest-c108", "right-password");
        var controller = CreateController(db);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Login));

        var result = await controller.Login(new LoginGameUserEntityRequest
        {
            UserName = "guest-c108",
            Password = "wrong-password",
            PackageId = CommerceTestContext.PackageId,
        });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal((int)AccountErrorCode.AccountOrPasswordError, ClientApiResultReader.Code(root));
        Assert.Equal("账号或密码错误", ClientApiResultReader.Message(root));
    }

    [Fact]
    public async Task GameUser_Get_RejectsAccessTokenFromAnotherUser()
    {
        using var db = new ClientApiTestDb();
        var tokenUser = db.SeedUser(1001, "guest-token");
        db.SeedUser(1002, "guest-target");
        var issuer = CreateTokenIssuer();
        var token = await issuer.IssueAsync(tokenUser, "Guest");
        var controller = CreateController(db, issuer);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.Get));

        var result = await controller.Get(new QueryByIdGameUserEntityRequest
        {
            Id = 1002,
            AccessToken = token.Token,
        });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal((int)AuthErrorCode.AuthorizeInvalid, ClientApiResultReader.Code(root));
        Assert.Equal("授权无效", ClientApiResultReader.Message(root));
    }

    [Fact]
    public async Task GameUser_LogOff_WithValidTokenMarksAccountDeleting()
    {
        using var db = new ClientApiTestDb();
        var user = db.SeedUser(1001, "guest-c108");
        var issuer = CreateTokenIssuer();
        var token = await issuer.IssueAsync(user, "Guest");
        var controller = CreateController(db, issuer);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.LogOff));

        var result = await controller.LogOff(new GameUserLogOffRequest
        {
            Id = user.Id,
            AccessToken = token.Token,
        });

        var root = ClientApiResultReader.Read(result);
        var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Equal(GameUserStatus.Deleted, saved.Status);
        Assert.NotNull(saved.DeletedTime);
    }

    [Fact]
    public async Task GameUser_BindPhone_WithValidTokenBindsAndPersists()
    {
        using var db = new ClientApiTestDb();
        var user = db.SeedUser(1001, "guest-c108");
        var issuer = CreateTokenIssuer();
        var token = await issuer.IssueAsync(user, "Guest");
        var controller = CreateController(db, issuer);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.BindPhone));

        var result = await controller.BindPhone(new BindPhoneGameUserRequest
        {
            UserId = user.Id,
            Phone = "13800138000",
            AccessToken = token.Token,
        });

        var root = ClientApiResultReader.Read(result);
        var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Equal("13800138000", saved.Phone);
    }

    [Fact]
    public async Task GameUser_Unbind_PhoneAndEmail_ClearBoundFields()
    {
        using var db = new ClientApiTestDb();
        var user = db.SeedUser(2001, "player@example.test", "right-password", email: "player@example.test");
        var issuer = CreateTokenIssuer();
        var token = await issuer.IssueAsync(user, "Guest");
        var controller = CreateController(db, issuer);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.BindPhone));

        var bindResult = await controller.BindPhone(new BindPhoneGameUserRequest
        {
            UserId = user.Id,
            Phone = "13800138000",
            AccessToken = token.Token,
        });
        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(bindResult)));

        var unbindPhone = await controller.Unbind(new GameUserUnbindRequest
        {
            Id = user.Id,
            Type = "phone",
            AccessToken = token.Token,
        });
        var unbindEmail = await controller.Unbind(new GameUserUnbindRequest
        {
            Id = user.Id,
            Type = "email",
            AccessToken = token.Token,
        });

        var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(unbindPhone)));
        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(unbindEmail)));
        Assert.Null(saved.Phone);
        Assert.Null(saved.Email);
        Assert.Null(saved.EmailPassword);
    }

    [Fact]
    public async Task GameUser_EmailLogin_AcceptsCorrectPassword_RejectsWrongAndMissingAccount()
    {
        using var db = new ClientApiTestDb();
        // SeedUser 用 Argon2id 写入 EmailPassword，与生产 GameUserPasswordService 一致
        db.SeedUser(2001, "player@example.test", "right-password", email: "player@example.test");
        var controller = CreateController(db);
        ClientIdentityTestContext.Attach(db, controller, nameof(GameUserController.EmailLogin));

        // 正确密码 -> 登录成功（Argon2id 常量时间比对通过）
        var ok = await controller.EmailLogin(new LoginGameUserEntityRequest
        {
            UserName = "player@example.test",
            Password = "right-password",
            PackageId = CommerceTestContext.PackageId,
        });
        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(ok)));

        // 错误密码 -> 账号或密码错误
        var bad = await controller.EmailLogin(new LoginGameUserEntityRequest
        {
            UserName = "player@example.test",
            Password = "wrong-password",
            PackageId = CommerceTestContext.PackageId,
        });
        Assert.Equal("账号或密码错误", ClientApiResultReader.Message(ClientApiResultReader.Read(bad)));

        // 账号不存在 -> 统一返回账号或密码错误（执行假 Verify 抵御账号枚举，不泄露账号是否存在）
        var none = await controller.EmailLogin(new LoginGameUserEntityRequest
        {
            UserName = "nobody@example.test",
            Password = "anything",
            PackageId = CommerceTestContext.PackageId,
        });
        Assert.Equal("账号或密码错误", ClientApiResultReader.Message(ClientApiResultReader.Read(none)));
    }

    private static GameUserController CreateController(ClientApiTestDb db, ClientApiTokenIssuer? issuer = null)
    {
        db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        return new GameUserController(
            db.Repository<GameUserEntity>(),
            issuer ?? CreateTokenIssuer(),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()),
            db.Repository<GameUserEmailEntity>(),
            new GameUserPasswordService());
    }

    private static ClientApiTokenIssuer CreateTokenIssuer()
    {
        return new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
    }
}

internal static class ClientIdentityTestContext
{
    public static Microsoft.AspNetCore.Http.IHttpContextAccessor Accessor(ClientApiTestDb db)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ApplyCredential(db, context, db.TestApplication.Id);
        return new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = context };
    }

    public static void Attach(ClientApiTestDb db, Microsoft.AspNetCore.Mvc.Controller controller, string? action = null)
    {
        db.InitBusinessTables(typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity), typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
            db.SeedPackage(CommerceTestContext.PackageId, "identity.fixture");
        db.AttachContext(controller);
        if (action != null) controller.Request.Path = "/api/" + controller.GetType().Name.Replace("Controller", string.Empty) + "/" + action;
        // 使用真实持久化密钥验证签名；完整请求体和 MVC 绑定由 PostgreSQL HTTP 用例覆盖。
        ApplyCredential(db, controller.HttpContext, db.TestApplication.Id);
    }

    public static void ApplyCredential(ClientApiTestDb db, Microsoft.AspNetCore.Http.HttpContext context, long applicationId)
    {
        ApplyCredential(db.MainDb, context, applicationId);
    }

    internal static void ApplyCredential(global::SqlSugar.ISqlSugarClient database, Microsoft.AspNetCore.Http.HttpContext context, long applicationId)
    {
        database.CodeFirst.InitTables(typeof(AppSignatureKeyEntity));
        var key = database.Queryable<AppSignatureKeyEntity>().First(x => x.ApplicationId == applicationId);
        if (key == null)
        {
            key = new AppSignatureKeyEntity { ApplicationId = applicationId, Kid = "identity-fixture-" + applicationId,
                Secret = "identity-fixture-secret", IsEnabled = true };
            GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(database, key);
        }
        ClientApiTestDb.SignRequest(database, context, key);
    }
}
