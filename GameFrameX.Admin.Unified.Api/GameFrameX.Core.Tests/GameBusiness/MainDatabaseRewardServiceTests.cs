using GameFrameX.Application.NoticeCenter.GameRewardTemplate;
using GameFrameX.Application.NoticeCenter.GameRewardTemplate.Dto;
using GameFrameX.Application.NoticeCenter.GameRewardTemplateGroup;
using GameFrameX.Application.NoticeCenter.GameRewardTemplateGroup.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseRewardServiceTests
{
    [Fact]
    public async Task CreateSelectAndCopySnapshot_PreserveRewardValidationWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameRewardTemplate/add", "gameRewardTemplate/copySnapshot", "gameRewardTemplate/page", "gameRewardTemplate/select", "gameRewardTemplateGroup/add"))
        {
            database.InitBusinessTables(typeof(GameRewardTemplateEntity), typeof(GameRewardTemplateGroupEntity), typeof(GameGoodsEntity));
            database.Insert(new GameGoodsEntity { Id = 1, ApplicationId = database.ApplicationId, ConfigId = 10, Name = "reward item" });
            var groups = new SqlSugarRepository<GameRewardTemplateGroupEntity> { Context = database.MainDb };
            var groupService = new GameRewardTemplateGroupService(groups);
            await database.AssertDeniedAsync("gameRewardTemplateGroup/add", () => groupService.AddAsync(new AddGameRewardTemplateGroupEntityRequest
            {
                Name = "rewards", Description = "rewards", IsEnabled = true
            }));
            var group = await database.CallAsync("gameRewardTemplateGroup/add", () => groupService.AddAsync(new AddGameRewardTemplateGroupEntityRequest
            {
                Name = "rewards", Description = "rewards", IsEnabled = true
            }));
            var service = new GameRewardTemplateService(new SqlSugarRepository<GameRewardTemplateEntity>
            {
                Context = database.MainDb
            }, groups);
            var created = await database.CallAsync("gameRewardTemplate/add", () => service.AddAsync(new AddGameRewardTemplateEntityRequest
            {
                Name = "gift", Description = "gift", GroupId = group.Id,
                RewardItemsJson = "[{\"id\":1,\"itemId\":10,\"count\":2}]", IsEnabled = true
            }));
            await database.AssertDeniedAsync("gameRewardTemplate/copySnapshot", () => service.CopySnapshotAsync(new GameRewardTemplateSnapshotRequest { Id = created.Id }));
            var snapshot = await database.CallAsync("gameRewardTemplate/copySnapshot", () => service.CopySnapshotAsync(new GameRewardTemplateSnapshotRequest { Id = created.Id }));
            Assert.Equal(group.Id, snapshot.GroupId);
            Assert.Equal(1, snapshot.SnapshotSchemaVersion);
            Assert.Equal(created.Id, Assert.Single(await database.CallAsync("gameRewardTemplate/select", () => service.SelectAsync(new BaseSelectPageRequest { SearchKey = "gift" }))).Id);
            await database.AssertDeniedAsync("gameRewardTemplate/page", () => service.PageAsync(new PageGameRewardTemplateEntityRequest { GroupId = group.Id }));
            Assert.Equal("rewards", Assert.Single((await database.CallAsync("gameRewardTemplate/page", () => service.PageAsync(new PageGameRewardTemplateEntityRequest { GroupId = group.Id }))).Items).GroupName);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameRewardTemplate/add", () => service.AddAsync(new AddGameRewardTemplateEntityRequest
            {
                Name = "invalid", Description = "invalid", GroupId = group.Id,
                RewardItemsJson = "[{\"id\":1,\"count\":0}]"
            })));
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameRewardTemplate/add", () => service.AddAsync(new AddGameRewardTemplateEntityRequest
            {
                Name = "missing", Description = "missing", GroupId = group.Id + 1,
                RewardItemsJson = snapshot.RewardItemsJson
            })));
        }
    }
}