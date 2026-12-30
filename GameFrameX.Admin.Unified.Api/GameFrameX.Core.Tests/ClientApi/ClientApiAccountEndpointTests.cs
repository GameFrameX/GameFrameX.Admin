using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.GameAccount.Dto;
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
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.Register));

            var result = await controller.Register(new GameAccountGuestRegisterRequest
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
    }

    [Fact]
    public async Task GameUser_Register_RejectsDuplicateUserName()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedUser(1001, "guest-c108");
            var controller = CreateController(db);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.Register));

            var result = await controller.Register(new GameAccountGuestRegisterRequest
            {
                UserName = "guest-c108",
                Password = "password",
                PackageId = CommerceTestContext.PackageId,
            });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AccountErrorCode.AccountExists, ClientApiResultReader.Code(root));
            Assert.Equal("账号已存在", ClientApiResultReader.Message(root));
        }
    }

    [Fact]
    public async Task GameUser_Get_RejectsAccessTokenFromAnotherUser()
    {
        using (var db = new ClientApiTestDb())
        {
            var tokenUser = db.SeedUser(1001, "guest-token");
            db.SeedUser(1002, "guest-target");
            var issuer = CreateTokenIssuer();
            var token = await issuer.IssueAsync(tokenUser, "Guest");
            var controller = CreateController(db, issuer);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.Get));

            var result = await controller.Get(new GameAccountQueryByIdRequest
            {
                Id = 1002,
                AccessToken = token.Token,
            });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AuthErrorCode.AuthorizeInvalid, ClientApiResultReader.Code(root));
            Assert.Equal("授权无效", ClientApiResultReader.Message(root));
        }
    }

    [Fact]
    public async Task GameUser_LogOff_WithValidTokenMarksAccountDeleting()
    {
        using (var db = new ClientApiTestDb())
        {
            var user = db.SeedUser(1001, "guest-c108");
            var issuer = CreateTokenIssuer();
            var token = await issuer.IssueAsync(user, "Guest");
            var controller = CreateController(db, issuer);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.LogOff));

            var result = await controller.LogOff(new GameAccountLogOffRequest
            {
                Id = user.Id,
                AccessToken = token.Token,
            });

            var root = ClientApiResultReader.Read(result);
            var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Empty(ClientApiResultReader.Data(root).EnumerateObject());
            Assert.Equal(GameUserStatus.Deleted, saved.Status);
            Assert.NotNull(saved.DeletedTime);
        }
    }

    [Fact]
    public async Task GameUser_BindPhone_WithValidTokenBindsAndPersists()
    {
        using (var db = new ClientApiTestDb())
        {
            var user = db.SeedUser(1001, "guest-c108");
            var issuer = CreateTokenIssuer();
            var token = await issuer.IssueAsync(user, "Guest");
            var controller = CreateController(db, issuer);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.BindPhone));

            var result = await controller.BindPhone(new GameAccountBindPhoneRequest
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
    }

    [Fact]
    public async Task GameUser_Unbind_PhoneAndEmail_ClearBoundFields()
    {
        using (var db = new ClientApiTestDb())
        {
            var user = db.SeedUser(2001, "player@example.test", "right-password", email: "player@example.test");
            var issuer = CreateTokenIssuer();
            var token = await issuer.IssueAsync(user, "Guest");
            var controller = CreateController(db, issuer);
            ClientIdentityTestContext.Attach(db, controller, nameof(GameAccountController.BindPhone));

            var bindResult = await controller.BindPhone(new GameAccountBindPhoneRequest
            {
                UserId = user.Id,
                Phone = "13800138000",
                AccessToken = token.Token,
            });
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(bindResult)));

            var unbindPhone = await controller.Unbind(new GameAccountUnbindRequest
            {
                Id = user.Id,
                Type = "phone",
                AccessToken = token.Token,
            });
            var unbindEmail = await controller.Unbind(new GameAccountUnbindRequest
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
    }

    [Fact]
    public async Task PasswordDistinguishesEmailAndUsernameAndRejectsAmbiguity()
    {
        using (var database = new ClientApiTestDb())
        {
            var passwords = new GameUserPasswordService();
            var provider = new PasswordLoginProvider(database.MainDb, passwords);
            database.SeedUser(2001, "player", "first-password", email: "player@example.test");
            var hash = passwords.Hash("second-password");
            await database.MainDb.Updateable<GameUserEntity>().SetColumns(row => row.EmailPassword == hash)
                .Where(row => row.Id == 2001).ExecuteCommandAsync();
            Task<GameLoginProof?> Verify(string identifier, string password)
            {
                return provider.VerifyAsync(1, 1, global::System.Text.Json.JsonSerializer.SerializeToElement(
                    new { Identifier = identifier, Password = password }), default);
            }
            Assert.Equal(2001L, (await Verify("player", "first-password"))?.ExistingUserId);
            Assert.Equal(2001L, (await Verify("player@example.test", "second-password"))?.ExistingUserId);
            Assert.Null(await Verify("player", "second-password"));
            Assert.Null(await Verify("player@example.test", "first-password"));
            Assert.Null(await Verify("absent", "first-password"));
            database.SeedUser(2002, "player@example.test", "first-password");
            Assert.Null(await Verify("player@example.test", "first-password"));
            Assert.Null(await Verify("player@example.test", "second-password"));
            Assert.Equal(2, await database.MainDb.Queryable<GameUserEntity>().CountAsync());
        }
    }

    private static GameAccountController CreateController(ClientApiTestDb db, ClientApiTokenIssuer? issuer = null)
    {
        db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        return new GameAccountController(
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
