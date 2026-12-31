using GameFrameX.Application.ClientDelivery.GameAppVersionDefinition;
using GameFrameX.Application.ClientDelivery.GameAppVersionDefinition.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game.Release;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class MainDatabaseVersionDefinitionTests
{
    [Fact]
    public async Task Page_FiltersNameWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            await database.AssertDeniedAsync("gameAppVersionDefinition/page", () => service.PageAsync(new PageGameAppVersionDefinitionRequest { SearchKey = " 1.1 " }));
            Assert.Single((await database.CallAsync("gameAppVersionDefinition/page", () => service.PageAsync(new PageGameAppVersionDefinitionRequest { SearchKey = " 1.1 " }))).Items);
        }
    }

    [Fact]
    public async Task Page_WithoutFilterReturnsMainDatabaseDefinitions()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            Assert.Equal(2, (await database.CallAsync("gameAppVersionDefinition/page", () => service.PageAsync(new PageGameAppVersionDefinitionRequest()))).Items.Count());
        }
    }

    [Fact]
    public async Task Select_FiltersNameWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            Assert.Equal("1.0.0", Assert.Single(await database.CallAsync("gameAppVersionDefinition/select", () => service.SelectAsync(new BaseSelectPageRequest { SearchKey = "1.0.0" }))).Value);
        }
    }

    [Fact]
    public async Task Add_RejectsDuplicateNameInMainDatabase()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameAppVersionDefinition/add", () => service.AddAsync(new AddGameAppVersionDefinitionRequest { Name = "1.0.0" })));
        }
    }

    [Fact]
    public async Task Add_AcceptsNewNameWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            Assert.Equal("2.0.0", (await database.CallAsync("gameAppVersionDefinition/add", () => service.AddAsync(new AddGameAppVersionDefinitionRequest { Name = "2.0.0", Description = "next" }))).Name);
        }
    }

    [Fact]
    public async Task Update_ExcludesOwnIdFromNameUniqueness()
    {
        using (var database = new LegacyAdminTestDatabase("gameAppVersionDefinition/add", "gameAppVersionDefinition/page", "gameAppVersionDefinition/select", "gameAppVersionDefinition/update"))
        {
            var service = await CreateServiceAsync(database);
            var row = Assert.Single((await database.CallAsync("gameAppVersionDefinition/page", () => service.PageAsync(new PageGameAppVersionDefinitionRequest { SearchKey = "1.0.0" }))).Items);
            await database.CallAsync("gameAppVersionDefinition/update", () => service.UpdateAsync(new UpdateGameAppVersionDefinitionRequest
            {
                Id = row.Id, RowVersion = row.RowVersion, Name = "1.0.0", Description = "changed"
            }));
            Assert.Equal("changed", Assert.Single((await database.CallAsync("gameAppVersionDefinition/page", () => service.PageAsync(new PageGameAppVersionDefinitionRequest { SearchKey = "1.0.0" }))).Items).Description);
        }
    }

    private static async Task<GameAppVersionDefinitionService> CreateServiceAsync(LegacyAdminTestDatabase database)
    {
        database.InitBusinessTables(typeof(GameAppVersionDefinitionEntity));
        var service = new GameAppVersionDefinitionService(new SqlSugarRepository<GameAppVersionDefinitionEntity>
        {
            Context = database.MainDb
        });
        await database.CallAsync("gameAppVersionDefinition/add", () => service.AddAsync(new AddGameAppVersionDefinitionRequest { Name = "1.0.0", Description = "initial" }));
        await database.CallAsync("gameAppVersionDefinition/add", () => service.AddAsync(new AddGameAppVersionDefinitionRequest { Name = "1.1.0", Description = "next" }));
        return service;
    }
}