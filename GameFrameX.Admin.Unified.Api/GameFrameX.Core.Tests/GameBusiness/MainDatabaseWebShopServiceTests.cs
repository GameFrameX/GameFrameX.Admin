using GameFrameX.Application.CommerceCenter.GameWebShop;
using GameFrameX.Application.CommerceCenter.GameWebShop.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseWebShopServiceTests
{
    [Fact]
    public async Task CreateAndFilter_PreserveCommodityWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameWebShop/add", "gameWebShop/page"))
        {
            using (var client = new HttpClient())
            {
                database.InitBusinessTables(typeof(GameWebShopEntity), typeof(GameGoodsEntity));
                var service = new GameWebShopService(new SqlSugarRepository<GameWebShopEntity>
                {
                    Context = database.MainDb
                }, client);
                var created = await database.CallAsync("gameWebShop/add", () => service.AddAsync(new AddGameWebShopEntityRequest
                {
                    Name = "gift", Description = "gift", Logo = "gift.png", KeyWords = "gift",
                    Price = "12", RealPrice = "10", ItemJson = "[]", IsUp = true, Weight = 3
                }));
                await database.AssertDeniedAsync("gameWebShop/page", () => service.PageAsync(new PageGameWebShopEntityRequest { Title = "gift" }));
                var row = Assert.Single((await database.CallAsync("gameWebShop/page", () => service.PageAsync(new PageGameWebShopEntityRequest { Title = "gift" }))).Items);
                Assert.Equal(created.Id, row.Id);
                Assert.Equal("10", row.RealPrice);
                Assert.Empty((await database.CallAsync("gameWebShop/page", () => service.PageAsync(new PageGameWebShopEntityRequest { Title = "missing" }))).Items);
            }
        }
    }
}