using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Application.PlayerCenter.GamePlayer;
using GameFrameX.Application.PlayerCenter.GamePlayer.Dto;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabasePlayerServiceTests
{
    [Fact]
    public async Task SharedAccountWithoutApplicationAuthorization_CannotBeBannedOrUnsealed()
    {
        using (var database = new LegacyAdminTestDatabase("gameUser/ban", "gameUser/page", "gameUser/unseal"))
        {
            var user = database.SeedUser(100, "player");
            var service = new GameUserService(new SqlSugarRepository<GameUserEntity>
            {
                Context = database.MainDb
            });
            await database.AssertDeniedAsync("gameUser/page", () => service.PageAsync(new PageGameUserEntityRequest { UserName = "player" }));
            Assert.Equal(user.Id, Assert.Single((await database.CallAsync("gameUser/page", () => service.PageAsync(new PageGameUserEntityRequest { UserName = "player" }))).Items).Id);
            await database.AssertDeniedAsync("gameUser/ban", () => service.BanAsync(new DeleteGameUserEntityRequest { Id = user.Id }));
            Assert.Equal(GameUserStatus.Active, (await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(user.Id)).Status);
            await database.AssertDeniedAsync("gameUser/unseal", () => service.UnsealAsync(new DeleteGameUserEntityRequest { Id = user.Id }));
            Assert.Equal(GameUserStatus.Active, (await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(user.Id)).Status);
        }
    }

    [Fact]
    public async Task PlayerPage_FiltersAreaAndUpdatePreservesConcurrencyCheck()
    {
        using (var database = new LegacyAdminTestDatabase("gamePlayer/page", "gamePlayer/update"))
        {
            using (var client = new HttpClient())
            {
                database.SeedAreaClassify(300);
                database.SeedArea(10, 300);
                database.SeedArea(11, 300);
                database.SeedUser(100);
                var player = database.SeedPlayer(201, 100, 10, "one");
                database.SeedPlayer(202, 100, 11, "two");
                var service = new GamePlayerService(new SqlSugarRepository<GamePlayerEntity>
                {
                    Context = database.MainDb
                }, client);
                var row = Assert.Single((await database.CallAsync("gamePlayer/page", () => service.PageAsync(new GamePlayerPageRequest { AreaId = 10 }))).Items);
                Assert.Equal(player.Id.ToString(), row.PlayerId);
                var update = new GamePlayerUpdateRequest
                {
                    PlayerId = row.PlayerId, Name = "changed", UserId = 100, AreaId = 10, RowVersion = row.RowVersion
                };
                await database.AssertDeniedAsync("gamePlayer/update", () => service.UpdateAsync(update));
                await database.CallAsync("gamePlayer/update", () => service.UpdateAsync(update));
                Assert.Equal("changed", (await database.MainDb.Queryable<GamePlayerEntity>().InSingleAsync(player.Id)).Name);
                await Assert.ThrowsAnyAsync<Exception>(() => database.CallAsync("gamePlayer/update", () => service.UpdateAsync(update)));
                await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gamePlayer/update", () => service.UpdateAsync(new GamePlayerUpdateRequest { PlayerId = "999" })));
            }
        }
    }
}