using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Application.PlayerCenter.GameRole;
using GameFrameX.Application.PlayerCenter.GameRole.Dto;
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
            var user = database.SeedUser(100, userName: "player");
            var service = new GameUserService(new SqlSugarRepository<GameUserEntity>
            {
                Context = database.MainDb,
            });
            await database.AssertDeniedAsync("gameUser/page", () => service.PageAsync(new() { UserName = "player" }));
            Assert.Equal(user.Id, Assert.Single((await database.CallAsync("gameUser/page", () => service.PageAsync(new() { UserName = "player" }))).Items).Id);
            await database.AssertDeniedAsync("gameUser/ban", () => service.BanAsync(new() { Id = user.Id }));
            Assert.Equal(GameUserStatus.Active, (await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(user.Id)).Status);
            await database.AssertDeniedAsync("gameUser/unseal", () => service.UnsealAsync(new() { Id = user.Id }));
            Assert.Equal(GameUserStatus.Active, (await database.MainDb.Queryable<GameUserEntity>().InSingleAsync(user.Id)).Status);
        }
    }

    [Fact]
    public async Task RolePage_FiltersAreaAndUpdatePreservesConcurrencyCheck()
    {
        using (var database = new LegacyAdminTestDatabase("gameRole/page", "gameRole/update"))
        { using (var client = new HttpClient())
        {
            database.SeedAreaClassify(300);
            database.SeedArea(10, 300);
            database.SeedArea(11, 300);
            database.SeedUser(100);
            var role = database.SeedRole(201, 100, 10, name: "one");
            database.SeedRole(202, 100, 11, name: "two");
            var service = new GameRoleService(new SqlSugarRepository<GameRoleEntity>
            {
                Context = database.MainDb,
            }, client);
            var row = Assert.Single((await database.CallAsync("gameRole/page", () => service.PageAsync(new() { AreaId = 10 }))).Items);
            Assert.Equal(role.Id.ToString(), row.RoleId);
            var update = new UpdateGameRoleEntityRequest
            {
                RoleId = row.RoleId, Name = "changed", UserId = 100, AreaId = 10, RowVersion = row.RowVersion,
            };
            await database.AssertDeniedAsync("gameRole/update", () => service.UpdateAsync(update));
            await database.CallAsync("gameRole/update", () => service.UpdateAsync(update));
            Assert.Equal("changed", (await database.MainDb.Queryable<GameRoleEntity>().InSingleAsync(role.Id)).Name);
            await Assert.ThrowsAnyAsync<Exception>(() => database.CallAsync("gameRole/update", () => service.UpdateAsync(update)));
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameRole/update", () => service.UpdateAsync(new() { RoleId = "999" })));
        } }
    }
}
