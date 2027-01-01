using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>纯读父链与玩家集合的真实 SQL 回归；每例使用独立 PostgreSQL。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationReadOwnershipTests
{
    [Fact]
    public async Task MergePlan_RequiresTargetAndEverySourceInApplication_BeforeCount()
    {
        using (var database = Create())
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GameAreaMergePlanEntity>();
            var first = await Insert(db, new GameAreaEntity { ApplicationId = 101, Name = "same-name" });
            var second = await Insert(db, new GameAreaEntity { ApplicationId = 101, Name = "same-name" });
            var other = await Insert(db, new GameAreaEntity { ApplicationId = 202, Name = "same-name" });
            var visible = await Insert(db, new GameAreaMergePlanEntity { TargetServerId = first.Id, SourceServerIds = second.Id.ToString() });
            foreach (var sources in new[] { $"{second.Id},{other.Id}", $"{second.Id},999999", $"{second.Id},", "", $"{second.Id},{second.Id}" })
            {
                await Insert(db, new GameAreaMergePlanEntity { TargetServerId = first.Id, SourceServerIds = sources });
            }

            await Insert(db, new GameAreaMergePlanEntity { TargetServerId = other.Id, SourceServerIds = second.Id.ToString() });
            var query = ApplicationReadQuery.Apply(db.Queryable<GameAreaMergePlanEntity>(), 101);
            Assert.Equal(1, await query.Clone().CountAsync());
            Assert.Equal(visible.Id, Assert.Single(await query.ToListAsync()).Id);
        }
    }

    [Fact]
    public async Task PlayerCollection_UsesOnlyActiveApplicationProfiles_DespiteRemainingPlayers()
    {
        using (var database = Create())
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GamePlayerEntity, GameUserEntity, GameAppPlayerProfileEntity>();
            var active = await Insert(db, new GameUserEntity());
            var inactive = await Insert(db, new GameUserEntity());
            var unlinked = await Insert(db, new GameUserEntity());
            var area = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            await Insert(db, new GamePlayerEntity { UserId = inactive.Id, AreaId = area.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 101, UserId = active.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 101, UserId = inactive.Id, IsDeleted = true });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 202, UserId = inactive.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 202, UserId = unlinked.Id });
            Assert.Equal(new[] { active.Id }, await ApplicationReadQuery.Apply(db.Queryable<GameUserEntity>(), 101).Select(row => row.Id).ToArrayAsync());
            Assert.Equal(new[] { inactive.Id, unlinked.Id }.Order(), (await ApplicationReadQuery.Apply(db.Queryable<GameUserEntity>(), 202).Select(row => row.Id).ToArrayAsync()).Order());
            Assert.Equal(1, await db.Queryable<GamePlayerEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task PlayerParent_ExcludesCrossApplicationDeletedAndDanglingAreas()
    {
        using (var database = Create())
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GamePlayerEntity>();
            var own = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            var other = await Insert(db, new GameAreaEntity { ApplicationId = 202 });
            var deleted = await Insert(db, new GameAreaEntity { ApplicationId = 101, IsDeleted = true });
            var visible = await Insert(db, new GamePlayerEntity { AreaId = own.Id });
            foreach (var areaId in new[] { other.Id, deleted.Id, 999999L })
            {
                await Insert(db, new GamePlayerEntity { AreaId = areaId });
            }

            Assert.Equal(new[] { visible.Id }, await ApplicationReadQuery.Apply(db.Queryable<GamePlayerEntity>(), 101).Select(row => row.Id).ToArrayAsync());
        }
    }

    [Fact]
    public async Task MultipleParents_RejectMixedReferences_AndKeepAuthorizedRows()
    {
        using (var database = Create())
        {
            var db = database.Db;
            db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GameAppPackageEntity),
                typeof(GameAppAssetPackageVersionEntity), typeof(GameAppAssetPackageVersionHistoryEntity), typeof(GamePenaltyEntity), typeof(GamePenaltyAppealEntity),
                typeof(AdvertisementCallbackConfigEntity), typeof(GameAdvertisementRewardEntity), typeof(GamePlayerAdvertisementEntity),
                typeof(GameAppDeviceEntity), typeof(GameAppDeviceGroupEntity), typeof(GameAppDeviceGroupRelationEntity),
                typeof(GameOnlinePlayerSegmentEntity), typeof(GameOnlineConfigRolloutEntity), typeof(GameRedeemCodeChannelEntity),
                typeof(GameRedeemCodeChannelPlayerUsageEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameWebShopEntity), typeof(GameWebShopOrderEntity));
            var areaA = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            var areaB = await Insert(db, new GameAreaEntity { ApplicationId = 202 });
            var playerA = await Insert(db, new GamePlayerEntity { AreaId = areaA.Id });
            var playerB = await Insert(db, new GamePlayerEntity { AreaId = areaB.Id });
            var packageA = await Insert(db, new GameAppPackageEntity { ApplicationId = 101 });
            var packageB = await Insert(db, new GameAppPackageEntity { ApplicationId = 202 });
            var versionA = await Insert(db, new GameAppAssetPackageVersionEntity { ApplicationId = 101 });
            var versionB = await Insert(db, new GameAppAssetPackageVersionEntity { ApplicationId = 202 });
            var penaltyA = await Insert(db, new GamePenaltyEntity { ApplicationId = 101 });
            var penaltyB = await Insert(db, new GamePenaltyEntity { ApplicationId = 202 });
            var deviceA = await Insert(db, new GameAppDeviceEntity { ApplicationId = 101 });
            var groupA = await Insert(db, new GameAppDeviceGroupEntity { ApplicationId = 101 });
            var groupB = await Insert(db, new GameAppDeviceGroupEntity { ApplicationId = 202 });
            var segmentA = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = 101 });
            var segmentB = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = 202 });
            var channelA = await Insert(db, new GameRedeemCodeChannelEntity { ApplicationId = 101 });
            var shopA = await Insert(db, new GameWebShopEntity { ApplicationId = 101 });
            var shopB = await Insert(db, new GameWebShopEntity { ApplicationId = 202 });
            await Insert(db, new GameRedeemCodeEntity { ApplicationId = 101, AreaId = areaA.Id, Code = "same-code" });
            await Insert(db, new GameRedeemCodeEntity { ApplicationId = 202, AreaId = areaB.Id, Code = "same-code" });
            await Check(new GameAppAssetPackageVersionHistoryEntity { VersionId = versionA.Id }, new GameAppAssetPackageVersionHistoryEntity { VersionId = versionB.Id });
            await Check(new GamePenaltyAppealEntity { PenaltyId = penaltyA.Id }, new GamePenaltyAppealEntity { PenaltyId = penaltyB.Id });
            await Check(new AdvertisementCallbackConfigEntity { PackageId = packageA.Id }, new AdvertisementCallbackConfigEntity { PackageId = packageB.Id });
            await Check(new GameAdvertisementRewardEntity { PackageId = packageA.Id, AreaId = areaA.Id, Provider = "TopOn", TransactionId = "own", IdempotencyKey = $"adreward:{packageA.Id}:topon:own" }, new GameAdvertisementRewardEntity { PackageId = packageA.Id, AreaId = areaB.Id, Provider = "TopOn", TransactionId = "mixed", IdempotencyKey = $"adreward:{packageA.Id}:topon:mixed" });
            await Check(new GamePlayerAdvertisementEntity { PackageId = packageA.Id, AreaId = areaA.Id }, new GamePlayerAdvertisementEntity { PackageId = packageA.Id, AreaId = areaB.Id });
            await Check(new GameAppDeviceGroupRelationEntity { DeviceId = deviceA.Id, DeviceGroupId = groupA.Id }, new GameAppDeviceGroupRelationEntity { DeviceId = deviceA.Id, DeviceGroupId = groupB.Id });
            await Check(new GameOnlineConfigRolloutEntity { ServerId = areaA.Id, SegmentId = segmentA.Id }, new GameOnlineConfigRolloutEntity { ServerId = areaA.Id, SegmentId = segmentB.Id });
            await Check(new GameRedeemCodeChannelPlayerUsageEntity { ChannelId = channelA.Id, PlayerId = playerA.Id }, new GameRedeemCodeChannelPlayerUsageEntity { ChannelId = channelA.Id, PlayerId = playerB.Id });
            await Check(new GameRedeemCodeUseRecordEntity { AreaId = areaA.Id, PlayerId = playerA.Id, Code = "same-code" }, new GameRedeemCodeUseRecordEntity { AreaId = areaA.Id, PlayerId = playerB.Id, Code = "same-code" });
            await Check(new GameWebShopOrderEntity { AreaId = areaA.Id, PlayerId = playerA.Id, GameShopId = shopA.Id }, new GameWebShopOrderEntity { AreaId = areaA.Id, PlayerId = playerA.Id, GameShopId = shopB.Id });

            async Task Check<T>(T visible, T hidden) where T : EntityBase, new()
            {
                await Insert(db, visible);
                await Insert(db, hidden);
                Assert.Equal(new[] { visible.Id }, await ApplicationReadQuery.Apply(db.Queryable<T>(), 101).Select(row => row.Id).ToArrayAsync());
            }
        }
    }

    private static AuthorizationPipelineDatabase Create()
    {
        var database = new AuthorizationPipelineDatabase(PostgresTestDatabase.CreateRequired());
        foreach (var id in new long[] { 101, 202 })
        {
            database.Db.Insertable(new ApplicationEntity
                { Id = id, Name = $"ownership-{id}", Code = $"ownership-{id}" }).ExecuteCommand();
        }

        return database;
    }

    private static async Task<T> Insert<T>(ISqlSugarClient db, T row) where T : EntityBase, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite))
        {
            if (property.GetValue(row) == null)
            {
                property.SetValue(row, string.Empty);
            }
        }

        return await db.Insertable(row).ExecuteReturnEntityAsync();
    }
}