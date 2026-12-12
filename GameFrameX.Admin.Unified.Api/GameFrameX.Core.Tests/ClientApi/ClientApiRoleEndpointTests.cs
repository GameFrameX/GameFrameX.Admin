using GameFrameX.Entity.Enum;
using GameFrameX.Core.Tests.GameApi;
using Microsoft.AspNetCore.Http;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameRole;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Client.Api.GameRole.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiRoleEndpointTests
{
    [Fact]
    public async Task GameRole_Add_CreatesRoleWithVerifiedApplicationAndIdentity()
    {
        using var db = new ClientApiTestDb();
        db.SeedUser(1001, "role-user");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults(3001);
        var controller = CreateController(db, handler);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.Add(new AddGameRoleEntityRequest
        {
            UserId = 1001,
            AreaId = 2001,
            Name = "Hero",
            HairstyleConfigId = 7,
            HeroConfigId = 8,
        });

        var root = ClientApiResultReader.Read(result);
        var saved = await db.MainDb.Queryable<GameRoleEntity>().FirstAsync(u => u.Id == 3001);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Equal(1001, saved.UserId);
        Assert.Equal(1, handler.Count("/game/api/req_player_create"));
    }

    [Fact]
    public async Task GameRole_Add_RejectsMissingTrustedContext()
    {
        using var db = new ClientApiTestDb();
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);
        controller.HttpContext.Items.Clear();

        var error = await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Add(new AddGameRoleEntityRequest { UserId = 1001, AreaId = 2001, Name = "Hero", }));
        Assert.Equal(403, error.StatusCode);
    }

    [Fact]
    public async Task GameRole_ChangePlayerName_UpdatesNameAfterGameServerAccepts()
    {
        using var db = new ClientApiTestDb();
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001, name: "Old");
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var controller = CreateController(db, handler);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.ChangePlayerName(new GamePlayerChangeNameRequest { PlayerId = 3001, AreaId = 2001, Name = "New", });

        var root = ClientApiResultReader.Read(result);
        var saved = await db.MainDb.Queryable<GameRoleEntity>().FirstAsync(u => u.Id == 3001);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Equal("New", saved.Name);
    }

    [Fact]
    public async Task GameRole_ChangePlayerName_RejectsBlankName()
    {
        using var db = new ClientApiTestDb();
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.ChangePlayerName(new GamePlayerChangeNameRequest { PlayerId = 3001, AreaId = 2001, Name = " ", });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal((int)GameRoleErrorCode.RoleNameNotEmpty, ClientApiResultReader.Code(root));
        Assert.Equal("角色名称不能为空", ClientApiResultReader.Message(root));
    }

    [Fact]
    public async Task GameRole_GetList_ReturnsOnlyRequestedUserRoles()
    {
        using var db = new ClientApiTestDb();
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001, name: "Mine");
        db.SeedRole(3002, 1002, 2001, name: "Other");
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.GetList(new GetListGameRoleEntityRequest { UserId = 1001, });

        var root = ClientApiResultReader.Read(result);
        var data = ClientApiResultReader.Data(root);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Single(data.EnumerateArray());
        Assert.Equal(3001, data[0].GetProperty("Id").GetInt64());
    }

    [Fact]
    public async Task GameRole_GetAndGetById_ReturnRoleDetails()
    {
        using var db = new ClientApiTestDb();
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001, name: "Mine");
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var get = await controller.Get(new GetGameRoleEntityRequest { UserId = 1001, AreaId = 2001, });
        var getById = await controller.GetById(new GetByIdGameRoleEntityRequest { Id = "3001", });

        Assert.Equal("Mine", ClientApiResultReader.Data(ClientApiResultReader.Read(get)).GetProperty("Name").GetString());
        Assert.Equal("Area-2001", ClientApiResultReader.Data(ClientApiResultReader.Read(getById)).GetProperty("ServerName").GetString());
    }

    [Fact]
    public async Task GameRole_GetById_RejectsInvalidId()
    {
        using var db = new ClientApiTestDb();
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.GetById(new GetByIdGameRoleEntityRequest { Id = "not-a-role-id", });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal((int)GameRoleErrorCode.RoleNotFound, ClientApiResultReader.Code(root));
        Assert.Equal("角色不存在", ClientApiResultReader.Message(root));
    }

    [Fact]
    public async Task GameRole_Delete_FakeDeletesExistingRole()
    {
        using var db = new ClientApiTestDb();
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001);
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.Delete(new DeleteGameRoleEntityRequest { Id = 3001, });

        var root = ClientApiResultReader.Read(result);
        var saved = await db.MainDb.Queryable<GameRoleEntity>().Filter(null, true).FirstAsync(u => u.Id == 3001);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.True(saved.IsDeleted);
    }

    [Fact]
    public async Task GameRole_Login_IssuesGameTicketForOwnedRole()
    {
        using var db = new ClientApiTestDb();
        db.SeedUser(1001, "ticket-user");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001);
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        var accessToken = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == 1001), "Guest");
        var controller = CreateController(db, ClientApiRecordingHttpHandler.WithGameServerDefaults(), issuer);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.Login(new GamePlayerLoginRequest
        {
            PlayerId = 3001,
            AreaId = 2001,
            AccessToken = accessToken.Token,
        });

        var root = ClientApiResultReader.Read(result);
        var data = ClientApiResultReader.Data(root);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("GameLoginTicket").GetString()));
        Assert.Equal("wss://game.example.test/ws", data.GetProperty("RouteTarget").GetString());
    }

    [Fact]
    public async Task GameRole_Login_IgnoresUnknownLegacyContextFields()
    {
        using var db = new ClientApiTestDb();
        db.SeedUser(1001, "legacy-fields-user");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001);
        db.InitBusinessTables(typeof(GameUserEntity));
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        var accessToken = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().FirstAsync(u => u.Id == 1001), "Guest");
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var controller = CreateController(db, handler, issuer);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var result = await controller.Login(new GamePlayerLoginRequest
        {
            PlayerId = 3001,
            AreaId = 2001,
            AccessToken = accessToken.Token,
            ExtraFields = new Dictionary<string, JsonElement>
            {
                ["tenantId"] = JsonDocument.Parse("10").RootElement.Clone(), // c406-keep
                ["appId"] = JsonDocument.Parse("20").RootElement.Clone(), // c406-keep
                ["gameAppId"] = JsonDocument.Parse("30").RootElement.Clone(), // c406-keep
            },
        });

        var root = ClientApiResultReader.Read(result);
        Assert.Equal(0, ClientApiResultReader.Code(root));
        Assert.Single(handler.RequestBodies);
        using (var body = JsonDocument.Parse(handler.RequestBodies.Single()))
        {
            Assert.DoesNotContain("tenantId", body.RootElement.EnumerateObject().Select(property => property.Name), StringComparer.OrdinalIgnoreCase); // c406-keep
            Assert.DoesNotContain("appId", body.RootElement.EnumerateObject().Select(property => property.Name), StringComparer.OrdinalIgnoreCase); // c406-keep
            Assert.DoesNotContain("gameAppId", body.RootElement.EnumerateObject().Select(property => property.Name), StringComparer.OrdinalIgnoreCase); // c406-keep
        }

        Assert.DoesNotContain(handler.RequestUris, uri => uri.Contains("tenantId", StringComparison.OrdinalIgnoreCase)); // c406-keep
        Assert.DoesNotContain(handler.RequestUris, uri => uri.Contains("appId", StringComparison.OrdinalIgnoreCase)); // c406-keep
        Assert.DoesNotContain(handler.RequestUris, uri => uri.Contains("gameAppId", StringComparison.OrdinalIgnoreCase)); // c406-keep
    }

    [Fact]
    public async Task GameRole_Login_RejectsIdentityOverrideUserId()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedUser(1001, "identity-override-user");
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedRole(3001, 1001, 2001);
            db.InitBusinessTables(typeof(GameUserEntity));
            var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
            var accessToken = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().FirstAsync(user => user.Id == 1001), "Guest");
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = CreateController(db, handler, issuer);
            PlayerBusinessTestContext.Attach(controller, db, 1001);

            var result = await controller.Login(new GamePlayerLoginRequest
            {
                PlayerId = 3001,
                AreaId = 2001,
                AccessToken = accessToken.Token,
                ExtraFields = new Dictionary<string, JsonElement>
                {
                    ["userId"] = JsonDocument.Parse("9999").RootElement.Clone(), // c406-keep
                },
            });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AuthErrorCode.AuthorizeInvalid, ClientApiResultReader.Code(root));
            Assert.Equal("请求体不能包含身份覆盖字段", ClientApiResultReader.Message(root));
            Assert.Empty(handler.RequestBodies);
        }
    }

    [Fact]
    public async Task GameRole_Update_PreservesOwnerAndArea()
    {
        using var db = new ClientApiTestDb();
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        var role = db.SeedRole(3001, 1001, 2001, name: "Old");
        role.RowVersion = 7;
        await db.MainDb.Updateable(role).ExecuteCommandAsync();
        var controller = CreateController(db);
        PlayerBusinessTestContext.Attach(controller, db, 1001);

        var response = await controller.Update(new UpdateGameRoleEntityRequest
        {
            Id = 3001,
            UserId = 1001,
            AreaId = 2001,
            Name = "New",
        });
        Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(response)));
        var saved = await db.MainDb.Queryable<GameRoleEntity>().SingleAsync(x => x.Id == 3001);
        Assert.Equal("New", saved.Name);
        Assert.Equal(1001, saved.UserId);
        Assert.Equal(2001, saved.AreaId);
    }

    [Fact]
    public async Task GameRole_TwoApplications_ListsAndMutationsRespectAreaOwnership()
    {
        using var db = new ClientApiTestDb();
        db.SeedApplication(9002, "role-b");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedAreaClassify(20, 9002);
        db.SeedArea(2002, 20);
        db.SeedRole(3001, 1001, 2001, "甲角色");
        db.SeedRole(3002, 1001, 2002, "乙角色");
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var controller = CreateController(db, handler);
        PlayerBusinessTestContext.Attach(controller, db, 1001);
        var tokenA = controller.HttpContext.Request.Headers.Authorization.ToString()[7..];
        var identitySnapshot = JsonSerializer.Serialize(await db.MainDb.Queryable<GameUserEntity>().SingleAsync());
        var listA = await controller.GetList(new GetListGameRoleEntityRequest { UserId = 1001 });
        Assert.Equal(3001, listA.Data.Single().Id);
        Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.GetById(new() { Id = "3002" }))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Delete(new() { Id = 3002 }))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Add(new() { UserId = 1001, AreaId = 2002, Name = "跨应用" }))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Get(new() { UserId = 1001, AreaId = 2002 }))).StatusCode);
        var rename = await controller.ChangePlayerName(new() { PlayerId = 3001, AreaId = 2002, Name = "跨区服" });
        Assert.NotEqual(0, rename.Code);
        var update = await controller.Update(new() { Id = 3001, UserId = 1001, AreaId = 2002, Name = "迁移" });
        Assert.NotEqual(0, update.Code);
        Assert.Empty(handler.RequestUris);
        PlayerBusinessTestContext.Attach(controller, db, 1001, 9002);
        Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Login(new() { PlayerId = 3002, AreaId = 2002, AccessToken = tokenA }))).StatusCode);
        Assert.Equal(3002, (await controller.GetList(new() { UserId = 1001 })).Data.Single().Id);
        Assert.Equal("乙角色", (await controller.Get(new() { UserId = 1001, AreaId = 2002 })).Data.Name);
        Assert.Equal("乙角色", (await controller.GetById(new() { Id = "3002" })).Data.Name);
        Assert.Equal(0, (await controller.ChangePlayerName(new() { PlayerId = 3002, AreaId = 2002, Name = "乙改名" })).Code);
        Assert.Equal(0, (await controller.Update(new() { Id = 3002, UserId = 1001, AreaId = 2002, Name = "乙更新" })).Code);
        Assert.Equal(0, (await controller.Delete(new() { Id = 3002 })).Code);
        Assert.Equal("甲角色", (await db.MainDb.Queryable<GameRoleEntity>().SingleAsync(x => x.Id == 3001)).Name);
        var creator = CreateController(db, ClientApiRecordingHttpHandler.WithGameServerDefaults(3003));
        PlayerBusinessTestContext.Attach(creator, db, 1001, 9002);
        Assert.Equal(0, (await creator.Add(new() { UserId = 1001, AreaId = 2002, Name = "乙新角色" })).Code);
        Assert.Equal(2002, (await db.MainDb.Queryable<GameRoleEntity>().SingleAsync(x => x.Id == 3003)).AreaId);
        Assert.Equal(identitySnapshot, JsonSerializer.Serialize(await db.MainDb.Queryable<GameUserEntity>().SingleAsync()));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task GameRole_LoginAndAdd_PreserveBlockedProfile_WhileOtherApplicationLogsIn(bool deleted, int status)
    {
        using var db = new ClientApiTestDb();
        db.SeedApplication(9002, "role-b");
        db.SeedUser(1001, "shared-role-user");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedAreaClassify(20, 9002);
        db.SeedArea(2002, 20);
        db.SeedRole(3001, 1001, 2001);
        db.SeedRole(3002, 1001, 2002);
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        var token = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().SingleAsync(), "Guest");
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var controller = CreateController(db, handler, issuer);
        PlayerBusinessTestContext.Attach(controller, db, 1001);
        db.MainDb.Insertable(new GameAppPlayerProfileEntity { ApplicationId = db.TestApplication.Id, UserId = 1001, Status = status, IsDeleted = deleted, DeleteTime = 123, DeletedId = 456 }).ExecuteCommand();
        Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Login(new() { PlayerId = 3001, AreaId = 2001, AccessToken = token.Token }))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Add(new() { UserId = 1001, AreaId = 2001, Name = "不得重建" }))).StatusCode);
        Assert.Empty(handler.RequestUris);
        PlayerBusinessTestContext.Attach(controller, db, 1001, 9002);
        Assert.Equal(0, (await controller.Login(new() { PlayerId = 3002, AreaId = 2002, AccessToken = token.Token })).Code);
        var original = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().SingleAsync(x => x.ApplicationId == db.TestApplication.Id);
        Assert.Equal(status, original.Status);
        Assert.Equal(deleted, original.IsDeleted);
        Assert.Equal(123, original.DeleteTime);
        Assert.Equal(456, original.DeletedId);
        Assert.Equal(2, await db.MainDb.Queryable<GameRoleEntity>().CountAsync());
        Assert.Equal(GameFrameX.Entity.Enum.GameUserStatus.Active, (await db.MainDb.Queryable<GameUserEntity>().SingleAsync()).Status);
    }


    [Theory]
    [InlineData(PenaltyActionTypeEnum.Ban)]
    [InlineData(PenaltyActionTypeEnum.RestrictLogin)]
    public async Task GameRole_Login_RolePenaltyRequiresMatchingApplicationAndArea(PenaltyActionTypeEnum action)
    {
        using var db = new ClientApiTestDb();
        db.SeedApplication(9002, "role-b");
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedAreaClassify(20, 9002);
        db.SeedArea(2002, 20);
        db.SeedRole(3002, 1001, 2002);
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var controller = CreateController(db, handler, issuer);
        PlayerBusinessTestContext.Attach(controller, db, 1001, 9002);
        var token = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().SingleAsync(), "Guest", 9002);
        var request = new GamePlayerLoginRequest { PlayerId = 3002, AreaId = 2002, AccessToken = token.Token };
        var penalty = new GamePenaltyEntity
        {
            ApplicationId = db.TestApplication.Id, TargetType = PenaltyTargetTypeEnum.Role, TargetId = "3002",
            ActionType = action, Status = PenaltyStatusEnum.Active, Reason = "归属回归", RevokeReason = string.Empty,
        };
        await db.MainDb.Insertable(penalty).ExecuteCommandAsync();
        Assert.Equal(0, (await controller.Login(request)).Code);
        penalty.ApplicationId = 9002;
        penalty.AreaId = 2001;
        await db.MainDb.Updateable(penalty).ExecuteCommandAsync();
        Assert.Equal(0, (await controller.Login(request)).Code);
        penalty.AreaId = 2002;
        await db.MainDb.Updateable(penalty).ExecuteCommandAsync();
        Assert.Equal((int)GameRoleErrorCode.RoleBanned, (await controller.Login(request)).Code);
        Assert.Equal(2, handler.Count("/game/api/req_player_get_info"));
    }

    private static GameRoleController CreateController(
        ClientApiTestDb db,
        ClientApiRecordingHttpHandler? handler = null,
        ClientApiTokenIssuer? issuer = null,
        GameLoginTicketIssuer? ticketIssuer = null)
    {
        db.InitBusinessTables(typeof(GameRoleEntity), typeof(GameAreaEntity), typeof(GameUserEntity));
        return new GameRoleController(
            new HttpClient(handler ?? ClientApiRecordingHttpHandler.WithGameServerDefaults(), false),
            db.Repository<GameRoleEntity>(),
            db.Repository<GameAreaEntity>(),
            issuer ?? new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
            ticketIssuer ?? new GameLoginTicketIssuer(TestGameLoginTicketKeyResolver.Create(), FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60)));
    }

    private sealed class TestGameLoginTicketKeyResolver : IGameLoginTicketKeyResolver
    {
        private readonly GameLoginTicketSigningKey _key;

        private TestGameLoginTicketKeyResolver(GameLoginTicketSigningKey key)
        {
            _key = key;
        }

        public static TestGameLoginTicketKeyResolver Create()
        {
            using var rsa = RSA.Create(2048);
            var privateKeyPem = rsa.ExportPkcs8PrivateKeyPem();
            var publicKeyPem = rsa.ExportSubjectPublicKeyInfoPem();
            return new TestGameLoginTicketKeyResolver(GameLoginTicketSigningKey.CreateRsa("10-app-20-role-test", privateKeyPem, publicKeyPem));
        }

        public Task<GameLoginTicketSigningKey> ResolveSigningKeyAsync()
        {
            return Task.FromResult(_key);
        }

        public Task<IReadOnlyCollection<GameLoginTicketPublicKey>> GetPublicKeysAsync()
        {
            IReadOnlyCollection<GameLoginTicketPublicKey> keys = new[]
            {
                new GameLoginTicketPublicKey(_key.Kid, _key.Algorithm, _key.PublicKeyPem, null, null),
            };
            return Task.FromResult(keys);
        }
    }
}
