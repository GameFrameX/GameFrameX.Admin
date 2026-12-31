using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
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
        using (var server = DeviceLoginHttpTests.CreateServer(db))
        using (var client = server.CreateClient())
        {
            var tokenUser = db.SeedUser(1001, "guest-token");
            db.SeedUser(1002, "guest-target");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(tokenUser, "Guest", db.TestApplication.Id);

            _ = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.Get), new GameAccountQueryByIdRequest
            {
                Id = 1002,
                AccessToken = token.Token,
            }, HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task GameUser_LogOff_WithValidTokenMarksAccountDeleting()
    {
        using (var db = new ClientApiTestDb())
        using (var server = DeviceLoginHttpTests.CreateServer(db))
        using (var client = server.CreateClient())
        {
            var user = db.SeedUser(1001, "guest-c108");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(user, "Guest", db.TestApplication.Id);

            var result = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.LogOff), new GameAccountLogOffRequest
            {
                Id = user.Id,
                AccessToken = token.Token,
            });

            var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
            Assert.Equal(0, ClientApiResultReader.Code(result));
            Assert.Empty(ClientApiResultReader.Data(result).EnumerateObject());
            Assert.Equal(GameUserStatus.Deleted, saved.Status);
            Assert.NotNull(saved.DeletedTime);
        }
    }

    [Fact]
    public async Task GameUser_BindPhone_WithValidTokenBindsAndPersists()
    {
        using (var db = new ClientApiTestDb())
        using (var server = DeviceLoginHttpTests.CreateServer(db))
        using (var client = server.CreateClient())
        {
            var user = db.SeedUser(1001, "guest-c108");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(user, "Guest", db.TestApplication.Id);

            var result = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.BindPhone), new GameAccountBindPhoneRequest
            {
                UserId = user.Id,
                Phone = "13800138000",
                AccessToken = token.Token,
            });

            var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
            Assert.Equal(0, ClientApiResultReader.Code(result));
            Assert.Equal("13800138000", saved.Phone);
        }
    }

    [Fact]
    public async Task GameUser_Unbind_PhoneAndEmail_ClearBoundFields()
    {
        using (var db = new ClientApiTestDb())
        using (var server = DeviceLoginHttpTests.CreateServer(db))
        using (var client = server.CreateClient())
        {
            var user = db.SeedUser(2001, "player@example.test", "right-password", email: "player@example.test");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(user, "Guest", db.TestApplication.Id);

            var bindResult = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.BindPhone), new GameAccountBindPhoneRequest
            {
                UserId = user.Id,
                Phone = "13800138000",
                AccessToken = token.Token,
            });
            Assert.Equal(0, ClientApiResultReader.Code(bindResult));

            var unbindPhone = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.Unbind), new GameAccountUnbindRequest
            {
                Id = user.Id,
                Type = "phone",
                AccessToken = token.Token,
            });
            var unbindEmail = await SendAccountAsync(client, db.TestApplication.Id, nameof(GameAccountController.Unbind), new GameAccountUnbindRequest
            {
                Id = user.Id,
                Type = "email",
                AccessToken = token.Token,
            });

            var saved = await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == user.Id);
            Assert.Equal(0, ClientApiResultReader.Code(unbindPhone));
            Assert.Equal(0, ClientApiResultReader.Code(unbindEmail));
            Assert.Null(saved.Phone);
            Assert.Null(saved.Email);
            Assert.Null(saved.EmailPassword);
        }
    }

    private static async Task<JsonElement> SendAccountAsync(HttpClient client, long applicationId, string action,
        object request, HttpStatusCode expected = HttpStatusCode.OK, string bearer = "")
    {
        using (var response = await DeviceLoginHttpTests.SendSignedAsync(client, applicationId,
            "/api/GameAccount/" + action, JsonSerializer.Serialize(request), bearer))
        {
            Assert.Equal(expected, response.StatusCode);
            using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            {
                return document.RootElement.Clone();
            }
        }
    }

    [Fact]
    public async Task PlatformBindingsRoundTripIndependentlyWithBearerSession()
    {
        using (var database = new ClientApiTestDb())
        using (var server = DeviceLoginHttpTests.CreateServer(database))
        using (var client = server.CreateClient())
        {
            var applicationId = database.TestApplication.Id;
            var owner = database.SeedUser(1001, "platform-owner");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(owner, "Guest", applicationId);
            async Task VerifyAsync(string bind, object bindRequest, string unbind, object unbindRequest,
                Func<GameUserEntity, string?> readBinding)
            {
                var result = await SendAccountAsync(client, applicationId, bind, bindRequest, bearer: "Bearer " + token.Token);
                Assert.Equal(0, ClientApiResultReader.Code(result));
                Assert.Equal("platform-identifier", readBinding(await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(owner.Id)));
                if (unbindRequest is GameAccountUnbindAppleRequest apple)
                {
                    apple.Password = "wrong-password";
                    var denied = await SendAccountAsync(client, applicationId, unbind, apple, bearer: "Bearer " + token.Token);
                    Assert.Equal((int)AccountErrorCode.AccountOrPasswordError, ClientApiResultReader.Code(denied));
                    apple.Password = string.Empty;
                }
                result = await SendAccountAsync(client, applicationId, unbind, unbindRequest, bearer: "Bearer " + token.Token);
                Assert.Equal(0, ClientApiResultReader.Code(result));
                Assert.Null(readBinding(await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(owner.Id)));
            }

            var rejected = await SendAccountAsync(client, applicationId, nameof(GameAccountController.BindAppleGameUser),
                new GameAccountBindAppleRequest { UserId = owner.Id, AppleId = "known" }, bearer: "Bearer " + token.Token);
            Assert.Equal((int)AccountErrorCode.AccountAppleIdByOtherUser, ClientApiResultReader.Code(rejected));
            await VerifyAsync(nameof(GameAccountController.BindAppleGameUser),
                new GameAccountBindAppleRequest { UserId = owner.Id, AppleId = "platform-identifier" },
                nameof(GameAccountController.UnbindAppleGameUser),
                new GameAccountUnbindAppleRequest { UserId = owner.Id }, account => account.AppleId);
            await VerifyAsync(nameof(GameAccountController.BindGoogleGameUser),
                new GameAccountBindGoogleRequest { UserId = owner.Id, GoogleId = "platform-identifier" },
                nameof(GameAccountController.UnbindGoogleGameUser),
                new GameAccountUnbindGoogleRequest { UserId = owner.Id }, account => account.GoogleId);
            await VerifyAsync(nameof(GameAccountController.BindFacebook),
                new GameAccountBindFacebookRequest { UserId = owner.Id, FacebookId = "platform-identifier" },
                nameof(GameAccountController.UnbindFacebookGameUser),
                new GameAccountUnbindFacebookRequest { UserId = owner.Id }, account => account.FacebookId);
            await VerifyAsync(nameof(GameAccountController.BindQQ),
                new GameAccountBindQQRequest { UserId = owner.Id, QQId = "platform-identifier" },
                nameof(GameAccountController.UnbindQQGameUser),
                new GameAccountUnbindQQRequest { UserId = owner.Id }, account => account.QqId);
            await VerifyAsync(nameof(GameAccountController.BindWeChat),
                new GameAccountBindWeChatRequest { UserId = owner.Id, WeChatId = "platform-identifier" },
                nameof(GameAccountController.UnbindWeChatGameUser),
                new GameAccountUnbindWeChatRequest { UserId = owner.Id }, account => account.WeChatId);
        }
    }

    [Fact]
    public async Task AccountChangesRejectForeignPlayersAndApplicationsBeforeWriting()
    {
        using (var database = new ClientApiTestDb())
        using (var server = DeviceLoginHttpTests.CreateServer(database))
        using (var client = server.CreateClient())
        {
            var applicationId = database.TestApplication.Id;
            var owner = database.SeedUser(1001, "owner", email: "owner@example.test");
            var other = database.SeedUser(1002, "other", email: "other@example.test");
            var issuer = server.Services.GetRequiredService<ClientApiTokenIssuer>();
            var token = await issuer.IssueAsync(owner, "Email", applicationId);
            var foreign = await issuer.IssueAsync(owner, "Email", applicationId + 1);
            var legacy = await issuer.IssueAsync(owner, "Email");
            var bearer = "Bearer " + token.Token;
            foreach (var credential in new[] { "", "Bearer invalid", "Bearer " + foreign.Token, "Bearer " + legacy.Token })
            {
                await SendAccountAsync(client, applicationId, nameof(GameAccountController.ReActive),
                    new GameAccountReactivateRequest { Id = owner.Id }, HttpStatusCode.Forbidden, credential);
            }
            await SendAccountAsync(client, applicationId, nameof(GameAccountController.BindPhone),
                new GameAccountBindPhoneRequest { UserId = other.Id, Phone = "13800138000", AccessToken = token.Token },
                HttpStatusCode.Forbidden);
            await SendAccountAsync(client, applicationId, nameof(GameAccountController.LogOff),
                new GameAccountLogOffRequest { Id = owner.Id, AccessToken = foreign.Token }, HttpStatusCode.Forbidden, bearer);
            await SendAccountAsync(client, applicationId, nameof(GameAccountController.EmailReset),
                new GameAccountResetPasswordRequest { UserName = other.Email!, Code = "123456", Password = "new-password" },
                HttpStatusCode.Forbidden, bearer);
            Assert.Equal(GameUserStatus.Active, (await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(owner.Id)).Status);
            Assert.True(string.IsNullOrEmpty((await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(other.Id)).Phone));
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

    private static GameAccountController CreateController(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        return new GameAccountController(
            db.Repository<GameUserEntity>(),
            CreateTokenIssuer(),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()),
            db.Repository<GameUserEmailEntity>(),
            new GameUserPasswordService());
    }

    private static ClientApiTokenIssuer CreateTokenIssuer()
    {
        return new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
    }
}
