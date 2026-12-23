using GameFrameX.Application.ClientDelivery.AdvertisementReward;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class MainDatabaseAdvertisementLedgerTests
{
    [Fact]
    public async Task LedgerPageAndExport_KeepBusinessFiltersAndRejectDirectWrites()
    {
        using (var database = new ClientApiTestDb())
        {
            database.InitBusinessTables(typeof(GameAdvertisementRewardEntity));
            using (var authorization = new GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization(database.MainDb,
                "api/gameAdvertisementReward/page", "api/gameAdvertisementReward/export", "api/gameAdvertisementReward/add", "api/gameAdvertisementReward/update"))
            {
                database.SeedAreaClassify(20, GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.ApplicationId);
                database.SeedArea(10, 20);
                database.SeedPackage(6001, "ledger.fixture", GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.ApplicationId);
                database.MainDb.Insertable(new GameAdvertisementRewardEntity
                {
                    Id = 100, Provider = "TopOn", TransactionId = "transaction-100", RoleId = "role-100",
                    IdempotencyKey = "adreward:topon:transaction-100", AreaId = 10, PackageId = 6001,
                }).ExecuteCommand();
                var service = new GameAdvertisementRewardService(
                    new SqlSugarRepository<GameAdvertisementRewardEntity> { Context = database.MainDb });
                authorization.Enter("api/gameAdvertisementReward/page");
                Assert.Equal(100, Assert.Single((await service.PageAsync(new() { Provider = "TopOn", AreaId = 10 })).Items).Id);
                authorization.Enter("api/gameAdvertisementReward/export");
                Assert.Empty(await service.ExportAsync(new() { Provider = "UnityAds" }));
                Assert.Single(await service.ExportAsync(new() { TransactionId = "transaction-100" }));
                authorization.Enter("api/gameAdvertisementReward/add");
                await Assert.ThrowsAnyAsync<Exception>(() => service.AddAsync(new()));
                authorization.Enter("api/gameAdvertisementReward/update");
                await Assert.ThrowsAnyAsync<Exception>(() => service.UpdateAsync(new() { Id = 100 }));
            }
        }
    }
}
