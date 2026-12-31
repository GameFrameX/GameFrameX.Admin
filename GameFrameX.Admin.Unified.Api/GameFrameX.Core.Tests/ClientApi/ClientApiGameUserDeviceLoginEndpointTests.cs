using System.Text.Json;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.GameAccount.Dto;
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
    [InlineData(GameUserStatus.Active, "known-device", true)]
    [InlineData(GameUserStatus.Active, "unknown-device", false)]
    [InlineData(GameUserStatus.Active, "", false)]
    [InlineData(GameUserStatus.Deleted, "known-device", false)]
    [InlineData(GameUserStatus.Banned, "known-device", false)]
    public async Task BindingRequiresExistingActiveOwner(GameUserStatus status, string identifier, bool valid)
    {
        using (var database = new ClientApiTestDb())
        {
            CreateController(database);
            var user = database.SeedUser(3001, "existing", status: status, deviceId: "known-device");
            var token = await IssueActiveSourceAsync(database, user);
            var before = await Snapshot(database);
            var provider = new BindingLoginProvider(database.MainDb, CreateTokenIssuer());
            var result = await provider.VerifyAsync(database.TestApplication.Id, CommerceTestContext.PackageId,
                JsonSerializer.SerializeToElement(new { Kind = "device", Identifier = identifier, AccessToken = token.Token }), default);
            Assert.Equal(valid, result != null);
            Assert.Equal(before, await Snapshot(database));
        }
    }

    internal static async Task<string> Snapshot(ClientApiTestDb db)
    {
        return JsonSerializer.Serialize(new
        {
            Users = await db.MainDb.Queryable<GameUserEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync(),
            Profiles = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync(),
            Sessions = await db.MainDb.Queryable<SessionKeyEntity>().ClearFilter().OrderBy(x => x.Id).ToListAsync()
        });
    }

    private static GameAccountController CreateController(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEntity), typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        var controller = new GameAccountController(db.Repository<GameUserEntity>(), CreateTokenIssuer(),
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

    private static ClientApiTokenIssuer CreateTokenIssuer()
    {
        return new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
    }
}