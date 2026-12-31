using GameFrameX.Application.ClientDelivery.AdvertisementReward;
using GameFrameX.Application.ClientDelivery.AdvertisementReward.Dto;
using GameFrameX.Core.Export;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class MainDatabaseAdvertisementLedgerTests
{
    [Fact]
    public async Task LedgerPageAndExport_KeepBusinessFilters()
    {
        using (var database = new ClientApiTestDb())
        {
            database.InitBusinessTables(typeof(GameAdvertisementRewardEntity));
            using (var authorization = new Application.ReadServiceTestAuthorization(database.MainDb,
                       "api/gameAdvertisementReward/page", "api/gameAdvertisementReward/export"))
            {
                database.SeedAreaClassify(20, Application.ReadServiceTestAuthorization.ApplicationId);
                database.SeedArea(10, 20);
                database.SeedPackage(6001, "ledger.fixture", Application.ReadServiceTestAuthorization.ApplicationId);
                database.MainDb.Insertable(new GameAdvertisementRewardEntity
                {
                    Id = 100, Provider = "TopOn", TransactionId = "transaction-100", PlayerId = "player-100",
                    IdempotencyKey = "adreward:6001:topon:transaction-100", AreaId = 10, PackageId = 6001
                }).ExecuteCommand();
                var service = new GameAdvertisementRewardService(
                    new SqlSugarRepository<GameAdvertisementRewardEntity> { Context = database.MainDb });
                authorization.Enter("api/gameAdvertisementReward/page");
                Assert.Equal(100, Assert.Single((await service.PageAsync(new PageGameAdvertisementRewardEntityRequest { Provider = "TopOn", AreaId = 10 })).Items).Id);
                authorization.Enter("api/gameAdvertisementReward/export");
                var exported = await service.ExportAsync(new DataExportRequest<PageGameAdvertisementRewardEntityRequest>
                {
                    Query = new PageGameAdvertisementRewardEntityRequest { TransactionId = "transaction-100" },
                    Columns = new List<ExportColumnRequest> { new() { Field = "TransactionId" }, new() { Field = "IsSandbox" } }
                });
                using (var stream = Assert.IsType<Microsoft.AspNetCore.Mvc.FileStreamResult>(exported).FileStream)
                {
                    var cells = Assert.Single(MiniExcelLibs.MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>());
                    Assert.Equal("transaction-100", Assert.Single(cells).Value.ToString());
                    Assert.Contains("TransactionId", cells.Keys);
                }

                Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(await service.ExportAsync(new DataExportRequest<PageGameAdvertisementRewardEntityRequest>
                {
                    Query = new PageGameAdvertisementRewardEntityRequest { Provider = "UnityAds" },
                    Columns = new List<ExportColumnRequest> { new() { Field = "TransactionId" } }
                }));

                var additional = Enumerable.Range(101, 1000).Select(identifier => new GameAdvertisementRewardEntity
                {
                    Id = identifier, Provider = "TopOn", TransactionId = $"transaction-{identifier}", PlayerId = "player-100",
                    IdempotencyKey = $"adreward:6001:topon:transaction-{identifier}", AreaId = 10, PackageId = 6001
                }).ToList();
                database.MainDb.Insertable(additional).ExecuteCommand();
                foreach (var range in new[] { ExportRangeEnum.All, ExportRangeEnum.CurrentPage })
                {
                    var limited = await service.ExportAsync(new DataExportRequest<PageGameAdvertisementRewardEntityRequest>
                    {
                        Query = new PageGameAdvertisementRewardEntityRequest { Page = 1, PageSize = 1000 },
                        Range = range,
                        Columns = new List<ExportColumnRequest> { new() { Field = "transactionId" } }
                    });
                    using (var stream = Assert.IsType<Microsoft.AspNetCore.Mvc.FileStreamResult>(limited).FileStream)
                    {
                        Assert.Equal(1000, MiniExcelLibs.MiniExcel.Query(stream, true).Count());
                    }
                }
            }
        }
    }
}