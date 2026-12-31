using GameFrameX.Application.CommerceCenter.GameCommodity;
using GameFrameX.Application.CommerceCenter.GameCommodity.Dto;
using GameFrameX.Application.CommerceCenter.GameGoods;
using GameFrameX.Application.CommerceCenter.GameGoods.Dto;
using GameFrameX.Application.CommerceCenter.GameGoodsCatalogue;
using GameFrameX.Application.CommerceCenter.GameGoodsCatalogue.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseGoodsServiceTests
{
    [Fact]
    public async Task Goods_CreatePageSelectAndDuplicateGuard_WorkWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameGoods/add", "gameGoods/page", "gameGoods/selectString"))
        {
            database.InitBusinessTables(typeof(GameGoodsEntity), typeof(GameGoodsCatalogueEntity));
            database.Insert(new GameGoodsCatalogueEntity { Id = 1, ApplicationId = database.ApplicationId, Name = "catalogue" });
            var repository = new SqlSugarRepository<GameGoodsEntity> { Context = database.MainDb };
            var service = new GameGoodsService(repository);
            var created = await database.CallAsync("gameGoods/add", () => service.AddAsync(new AddGameGoodsEntityRequest
            {
                ConfigId = 1501, ClassifyId = 1, Name = "reward", Description = "reward description"
            }));
            await database.AssertDeniedAsync("gameGoods/page", () => service.PageAsync(new PageGameGoodsEntityRequest { ConfigId = 1501 }));
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameGoods/page", () => service.PageAsync(new PageGameGoodsEntityRequest
            {
                ConfigId = 1501
            }))).Items).Id);
            Assert.Equal(created.Id.ToString(), Assert.Single(await database.CallAsync("gameGoods/selectString", () => service.SelectStringAsync(new BaseSelectPageRequest
            {
                SearchKey = "reward"
            }))).Id);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameGoods/add", () => service.AddAsync(new AddGameGoodsEntityRequest
            {
                ConfigId = 1501, ClassifyId = 1, Name = "duplicate", Description = "duplicate"
            })));
        }
    }

    [Fact]
    public async Task Catalogue_CreateAndNameUniqueness_WorkWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameGoodsCatalogue/add", "gameGoodsCatalogue/page"))
        {
            database.InitBusinessTables(typeof(GameGoodsCatalogueEntity));
            var service = new GameGoodsCatalogueService(new SqlSugarRepository<GameGoodsCatalogueEntity>
            {
                Context = database.MainDb
            });
            await database.AssertDeniedAsync("gameGoodsCatalogue/add", () => service.AddAsync(new AddGameGoodsCatalogueEntityRequest
            {
                Name = "items", Description = "items description"
            }));
            var created = await database.CallAsync("gameGoodsCatalogue/add", () => service.AddAsync(new AddGameGoodsCatalogueEntityRequest
            {
                Name = "items", Description = "items description"
            }));
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameGoodsCatalogue/page", () => service.PageAsync(new PageGameGoodsCatalogueEntityRequest()))).Items).Id);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameGoodsCatalogue/add", () => service.AddAsync(new AddGameGoodsCatalogueEntityRequest
            {
                Name = "items", Description = "duplicate"
            })));
        }
    }

    [Fact]
    public async Task Commodity_CreateAndFilter_WorkWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameCommodity/add", "gameCommodity/page"))
        {
            database.InitBusinessTables(typeof(GameCommodityEntity), typeof(GameGoodsCatalogueEntity));
            database.Insert(new GameGoodsCatalogueEntity { Id = 1, ApplicationId = database.ApplicationId, Name = "catalogue" });
            var service = new GameCommodityService(new SqlSugarRepository<GameCommodityEntity>
            {
                Context = database.MainDb
            });
            await database.AssertDeniedAsync("gameCommodity/add", () => service.AddAsync(new AddGameCommodityEntityRequest
            {
                Status = "available", CategoryId = 1, Number = 5
            }));
            var created = await database.CallAsync("gameCommodity/add", () => service.AddAsync(new AddGameCommodityEntityRequest
            {
                Status = "available", CategoryId = 1, Number = 5
            }));
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameCommodity/page", () => service.PageAsync(new PageGameCommodityEntityRequest
            {
                CategoryId = 1, Status = "available"
            }))).Items).Id);
            Assert.Empty((await database.CallAsync("gameCommodity/page", () => service.PageAsync(new PageGameCommodityEntityRequest { CategoryId = 2 }))).Items);
        }
    }
}