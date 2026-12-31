using GameFrameX.Application.CommerceCenter.GameRedeemCodeChannel;
using GameFrameX.Application.CommerceCenter.GameRedeemCodeChannel.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseRedeemCodeServiceTests
{
    [Fact]
    public async Task Channel_CreateAndFilter_PreserveUsageLimitWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameRedeemCodeChannel/add", "gameRedeemCodeChannel/page", "gameRedeemCodeChannel/update"))
        {
            database.InitBusinessTables(typeof(GameRedeemCodeChannelEntity));
            var service = new GameRedeemCodeChannelService(new SqlSugarRepository<GameRedeemCodeChannelEntity>
            {
                Context = database.MainDb
            });
            var created = await database.CallAsync("gameRedeemCodeChannel/add", () => service.AddAsync(new AddGameRedeemCodeChannelEntityRequest
            {
                Name = "launch", Description = "launch", PlayerUsageLimit = 2
            }));
            await database.AssertDeniedAsync("gameRedeemCodeChannel/page", () => service.PageAsync(new PageGameRedeemCodeChannelEntityRequest { Name = "launch" }));
            var row = Assert.Single((await database.CallAsync("gameRedeemCodeChannel/page", () => service.PageAsync(new PageGameRedeemCodeChannelEntityRequest { Name = "launch" }))).Items);
            Assert.Equal(created.Id, row.Id);
            Assert.Equal(2, row.PlayerUsageLimit);
            Assert.Empty((await database.CallAsync("gameRedeemCodeChannel/page", () => service.PageAsync(new PageGameRedeemCodeChannelEntityRequest { Name = "missing" }))).Items);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameRedeemCodeChannel/add", () => service.AddAsync(new AddGameRedeemCodeChannelEntityRequest
            {
                Name = "invalid", Description = "invalid", PlayerUsageLimit = -1
            })));
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameRedeemCodeChannel/update", () => service.UpdateAsync(new UpdateGameRedeemCodeChannelEntityRequest
            {
                Id = created.Id + 1, Name = "missing", Description = "missing"
            })));
        }
    }
}