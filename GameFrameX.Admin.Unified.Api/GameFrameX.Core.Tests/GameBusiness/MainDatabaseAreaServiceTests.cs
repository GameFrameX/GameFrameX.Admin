using GameFrameX.Application.ServerCenter.GameArea;
using GameFrameX.Application.ServerCenter.GameArea.Dto;
using GameFrameX.Application.ServerCenter.GameAreaClassify;
using GameFrameX.Application.ServerCenter.GameAreaClassify.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseAreaServiceTests
{
    [Fact]
    public async Task DisabledArea_RemainsVisibleForManagementWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameArea/detail", "gameArea/page", "gameAreaClassify/update"))
        {
            using (var client = new HttpClient())
            {
                database.SeedAreaClassify(100);
                var area = database.SeedArea(101, 100, false);
                database.MainDb.QueryFilter.AddTableFilter<GameAreaEntity>(x => x.IsEnabled == true);
                var service = new GameAreaService(new SqlSugarRepository<GameAreaEntity>
                {
                    Context = database.MainDb
                }, new SqlSugarRepository<GameAreaClassifyEntity> { Context = database.MainDb }, client);
                await database.AssertDeniedAsync("gameArea/page", () => service.PageAsync(new PageGameAreaEntityRequest { IsEnabled = false }));
                var row = Assert.Single((await database.CallAsync("gameArea/page", () => service.PageAsync(new PageGameAreaEntityRequest { IsEnabled = false }))).Items);
                Assert.Equal(area.Id, row.Id);
                Assert.Equal("Asia", row.ClassifyIdName);
                Assert.False(row.IsEnabled);
                Assert.Equal(area.Id, (await database.CallAsync("gameArea/detail", () => service.GetAsync(new BaseIdRequest { Id = area.Id }))).Id);
            }
        }
    }

    [Fact]
    public async Task Classification_UpdateWithEmptyPassword_PreservesStoredSecret()
    {
        using (var database = new LegacyAdminTestDatabase("gameAreaClassify/update"))
        {
            var existing = database.SeedAreaClassify(100);
            var service = new GameAreaClassifyService(new SqlSugarRepository<GameAreaClassifyEntity>
            {
                Context = database.MainDb
            });
            await database.AssertDeniedAsync("gameAreaClassify/update", () => service.UpdateAsync(new UpdateGameAreaClassifyEntityRequest
            {
                Id = existing.Id, RowVersion = existing.RowVersion, Name = "updated", DockerPassword = ""
            }));
            await database.CallAsync("gameAreaClassify/update", () => service.UpdateAsync(new UpdateGameAreaClassifyEntityRequest
            {
                Id = existing.Id, RowVersion = existing.RowVersion, Name = "updated", Description = "updated",
                DockerPassword = ""
            }));
            var updated = await database.MainDb.Queryable<GameAreaClassifyEntity>().InSingleAsync(existing.Id);
            Assert.Equal("updated", updated.Name);
            Assert.Equal(existing.DockerPassword, updated.DockerPassword);
        }
    }
}