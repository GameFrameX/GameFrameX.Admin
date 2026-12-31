using GameFrameX.Application.Platform.TimeJob.GameTimeJob;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseTimeJobServiceTests
{
    [Fact]
    public async Task CreateAndFilter_ForceManualSourceWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameTimeJob/add", "gameTimeJob/page"))
        {
            database.InitBusinessTables(typeof(GameTimeJobEntity));
            var service = new GameTimeJobService(new SqlSugarRepository<GameTimeJobEntity>
            {
                Context = database.MainDb
            });
            var created = await database.CallAsync("gameTimeJob/add", () => service.AddAsync(new AddGameTimeJobEntityRequest
            {
                Name = "daily", Description = "daily", Cron = "0 0 1 * * ?", Source = "forged"
            }));
            await database.AssertDeniedAsync("gameTimeJob/page", () => service.PageAsync(new PageGameTimeJobEntityRequest { Name = "daily" }));
            var row = Assert.Single((await database.CallAsync("gameTimeJob/page", () => service.PageAsync(new PageGameTimeJobEntityRequest { Name = "daily" }))).Items);
            Assert.Equal(created.Id, row.Id);
            Assert.Equal("Manual", row.Source);
            Assert.Empty((await database.CallAsync("gameTimeJob/page", () => service.PageAsync(new PageGameTimeJobEntityRequest { Name = "missing" }))).Items);
        }
    }
}