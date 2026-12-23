using System.Text.Json;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>设备登录仅复用本人既有绑定；拒绝路径不得新增或改写账号、档案和会话。</summary>
public sealed class ClientApiGameUserDeviceLoginEndpointTests
{
    [Theory]
    [InlineData("known-device")]
    [InlineData("unknown-device")]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GameUser_DeviceLogin_WithoutSessionRejectsWithoutWrites(string deviceId)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db);
            db.SeedUser(3001, "existing", deviceId: "known-device");
            var before = await Snapshot(db);
            var error = await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.DeviceLogin(new LoginDeviceRequest { PackageId = CommerceTestContext.PackageId, DeviceId = deviceId }));
            Assert.Equal(403, error.StatusCode);
            Assert.Equal(before, await Snapshot(db));
        }
    }

    [Fact]
    public async Task GameUser_DeviceLogin_ExistingBindingReturnsPascalCaseTokenAndSessionKeyWithoutRegistering()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db);
            var user = db.SeedUser(3001, "existing", deviceId: "known-device");
            var token = await IssueActiveSourceAsync(db, user);
            controller.Request.Headers.Authorization = "Bearer " + token.Token;
            var result = await controller.DeviceLogin(new LoginDeviceRequest { PackageId = CommerceTestContext.PackageId, DeviceId = "known-device" });
            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(user.Id, data.GetProperty("Id").GetInt64());
            Assert.False(data.GetProperty("IsNewRegister").GetBoolean());
            Assert.Equal("Device", data.GetProperty("Provider").GetString());
            Assert.True(data.TryGetProperty("AccessToken", out var accessToken));
            Assert.False(string.IsNullOrWhiteSpace(accessToken.GetString()));
            Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("SessionKeyId").GetString()));
            Assert.Matches("^[0-9a-f]{64}$", data.GetProperty("SessionKeySecret").GetString());
            Assert.Equal(1, await db.MainDb.Queryable<GameUserEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
            Assert.Equal(2, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData(GameUserStatus.Deleted, AccountErrorCode.AccountDeleting, "账号处于注销状态")]
    [InlineData(GameUserStatus.Banned, AccountErrorCode.AccountDisabled, "账号已被禁用")]
    public async Task GameUser_DeviceLogin_RejectsDeletedAndDisabledAccount(GameUserStatus status, AccountErrorCode code, string message)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db);
            var user = db.SeedUser(3001, "existing", status: status, deviceId: "known-device");
            var token = await IssueActiveSourceAsync(db, user);
            controller.Request.Headers.Authorization = "Bearer " + token.Token;
            var before = await Snapshot(db);
            var root = ClientApiResultReader.Read(await controller.DeviceLogin(new LoginDeviceRequest { PackageId = CommerceTestContext.PackageId, DeviceId = "known-device" }));
            Assert.Equal((int)code, ClientApiResultReader.Code(root));
            Assert.Equal(message, ClientApiResultReader.Message(root));
            Assert.Equal(before, await Snapshot(db));
        }
    }

    internal static async Task<string> Snapshot(ClientApiTestDb db) => JsonSerializer.Serialize(new
    {
        Users = await db.MainDb.Queryable<GameUserEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync(),
        Profiles = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync(),
        Sessions = await db.MainDb.Queryable<SessionKeyEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync()
    });

    private static GameUserController CreateController(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        var controller = new GameUserController(db.Repository<GameUserEntity>(), CreateTokenIssuer(),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(), new GameUserPasswordService());
        ClientIdentityTestContext.Attach(db, controller);
        return controller;
    }

    internal static async Task<ClientApiTokenResponse> IssueActiveSourceAsync(ClientApiTestDb db, GameUserEntity user)
    {
        var kid = Guid.NewGuid().ToString("N");
        var token = await CreateTokenIssuer().IssueAsync(user, "Test", db.TestApplication.Id, kid);
        await new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()).IssueAsync(token.ExpireTime, db.TestApplication.Id, kid);
        return token;
    }

    private static ClientApiTokenIssuer CreateTokenIssuer() =>
        new(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
}
