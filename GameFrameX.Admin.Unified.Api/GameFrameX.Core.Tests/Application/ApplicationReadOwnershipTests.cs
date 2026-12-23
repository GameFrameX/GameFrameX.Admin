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

/// <summary>纯读父链与玩家集合的真实 SQL 回归；同时执行 SQLite 和独立 PostgreSQL。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationReadOwnershipTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergePlan_RequiresTargetAndEverySourceInApplication_BeforeCount(bool postgres)
    {
        using (var database = Create(postgres))
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GameAreaMergePlanEntity>();
            var first = await Insert(db, new GameAreaEntity { ApplicationId = 101, Name = "same-name" });
            var second = await Insert(db, new GameAreaEntity { ApplicationId = 101, Name = "same-name" });
            var other = await Insert(db, new GameAreaEntity { ApplicationId = 202, Name = "same-name" });
            var visible = await Insert(db, new GameAreaMergePlanEntity { TargetServerId = first.Id, SourceServerIds = second.Id.ToString() });
            foreach (var sources in new[] { $"{second.Id},{other.Id}", $"{second.Id},999999", $"{second.Id},", "", $"{second.Id},{second.Id}" })
                { await Insert(db, new GameAreaMergePlanEntity { TargetServerId = first.Id, SourceServerIds = sources }); }
            await Insert(db, new GameAreaMergePlanEntity { TargetServerId = other.Id, SourceServerIds = second.Id.ToString() });
            var query = ApplicationReadQuery.Apply(db.Queryable<GameAreaMergePlanEntity>(), 101);
            Assert.Equal(1, await query.Clone().CountAsync());
            Assert.Equal(visible.Id, Assert.Single(await query.ToListAsync()).Id);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlayerCollection_UsesOnlyActiveApplicationProfiles_DespiteRemainingRoles(bool postgres)
    {
        using (var database = Create(postgres))
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameUserEntity, GameAppPlayerProfileEntity>();
            var active = await Insert(db, new GameUserEntity());
            var inactive = await Insert(db, new GameUserEntity());
            var unlinked = await Insert(db, new GameUserEntity());
            var area = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            await Insert(db, new GameRoleEntity { UserId = inactive.Id, AreaId = area.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 101, UserId = active.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 101, UserId = inactive.Id, IsDeleted = true });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 202, UserId = inactive.Id });
            await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = 202, UserId = unlinked.Id });
            Assert.Equal(new[] { active.Id }, await ApplicationReadQuery.Apply(db.Queryable<GameUserEntity>(), 101).Select(row => row.Id).ToArrayAsync());
            Assert.Equal(new[] { inactive.Id, unlinked.Id }.Order(), (await ApplicationReadQuery.Apply(db.Queryable<GameUserEntity>(), 202).Select(row => row.Id).ToArrayAsync()).Order());
            Assert.Equal(1, await db.Queryable<GameRoleEntity>().CountAsync());
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoleParent_ExcludesCrossApplicationDeletedAndDanglingAreas(bool postgres)
    {
        using (var database = Create(postgres))
        {
            var db = database.Db;
            db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity>();
            var own = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            var other = await Insert(db, new GameAreaEntity { ApplicationId = 202 });
            var deleted = await Insert(db, new GameAreaEntity { ApplicationId = 101, IsDeleted = true });
            var visible = await Insert(db, new GameRoleEntity { AreaId = own.Id });
            foreach (var areaId in new[] { other.Id, deleted.Id, 999999L }) { await Insert(db, new GameRoleEntity { AreaId = areaId }); }
            Assert.Equal(new[] { visible.Id }, await ApplicationReadQuery.Apply(db.Queryable<GameRoleEntity>(), 101).Select(row => row.Id).ToArrayAsync());
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MultipleParents_RejectMixedReferences_AndKeepAuthorizedRows(bool postgres)
    {
        using (var database = Create(postgres))
        {
            var db = database.Db;
            db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GameRoleEntity), typeof(GameAppPackageEntity),
                typeof(GameAppAssetPackageVersionEntity), typeof(GameAppAssetPackageVersionHistoryEntity), typeof(GamePenaltyEntity), typeof(GamePenaltyAppealEntity),
                typeof(AdvertisementCallbackConfigEntity), typeof(GameAdvertisementRewardEntity), typeof(GameRoleAdvertisementEntity),
                typeof(GameAppDeviceEntity), typeof(GameAppDeviceGroupEntity), typeof(GameAppDeviceGroupRelationEntity),
                typeof(GameOnlinePlayerSegmentEntity), typeof(GameOnlineConfigRolloutEntity), typeof(GameRedeemCodeChannelEntity),
                typeof(GameRedeemCodeChannelRoleUsageEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameWebShopEntity), typeof(GameWebShopOrderEntity));
            var areaA = await Insert(db, new GameAreaEntity { ApplicationId = 101 });
            var areaB = await Insert(db, new GameAreaEntity { ApplicationId = 202 });
            var roleA = await Insert(db, new GameRoleEntity { AreaId = areaA.Id });
            var roleB = await Insert(db, new GameRoleEntity { AreaId = areaB.Id });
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
            await Check(new GameAdvertisementRewardEntity { PackageId = packageA.Id, AreaId = areaA.Id, IdempotencyKey = "own" }, new GameAdvertisementRewardEntity { PackageId = packageA.Id, AreaId = areaB.Id, IdempotencyKey = "mixed" });
            await Check(new GameRoleAdvertisementEntity { PackageId = packageA.Id, AreaId = areaA.Id }, new GameRoleAdvertisementEntity { PackageId = packageA.Id, AreaId = areaB.Id });
            await Check(new GameAppDeviceGroupRelationEntity { DeviceId = deviceA.Id, DeviceGroupId = groupA.Id }, new GameAppDeviceGroupRelationEntity { DeviceId = deviceA.Id, DeviceGroupId = groupB.Id });
            await Check(new GameOnlineConfigRolloutEntity { ServerId = areaA.Id, SegmentId = segmentA.Id }, new GameOnlineConfigRolloutEntity { ServerId = areaA.Id, SegmentId = segmentB.Id });
            await Check(new GameRedeemCodeChannelRoleUsageEntity { ChannelId = channelA.Id, RoleId = roleA.Id }, new GameRedeemCodeChannelRoleUsageEntity { ChannelId = channelA.Id, RoleId = roleB.Id });
            await Check(new GameRedeemCodeUseRecordEntity { AreaId = areaA.Id, PlayerId = roleA.Id, Code = "same-code" }, new GameRedeemCodeUseRecordEntity { AreaId = areaA.Id, PlayerId = roleB.Id, Code = "same-code" });
            await Check(new GameWebShopOrderEntity { AreaId = areaA.Id, RoleId = roleA.Id, GameShopId = shopA.Id }, new GameWebShopOrderEntity { AreaId = areaA.Id, RoleId = roleA.Id, GameShopId = shopB.Id });

            async Task Check<T>(T visible, T hidden) where T : EntityBase, new()
            {
                await Insert(db, visible);
                await Insert(db, hidden);
                Assert.Equal(new[] { visible.Id }, await ApplicationReadQuery.Apply(db.Queryable<T>(), 101).Select(row => row.Id).ToArrayAsync());
            }
        }
    }

    private static AuthorizationPipelineDatabase Create(bool postgres)
    {
        PostgresTestDatabase? pg = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out pg, out var reason, "c412_query_ownership");
            Skip.IfNot(available, reason);
        }
        var database = new AuthorizationPipelineDatabase(pg);
        if (postgres)
            { foreach (var id in new long[] { 101, 202 })
                { database.Db.Insertable(new Entity.Business.ApplicationEntity
                    { Id = id, Name = $"ownership-{id}", Code = $"ownership-{id}" }).ExecuteCommand(); } }
        return database;
    }

    private static async Task<T> Insert<T>(ISqlSugarClient db, T row) where T : EntityBase, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite))
            { if (property.GetValue(row) == null) { property.SetValue(row, string.Empty); } }
        return await db.Insertable(row).ExecuteReturnEntityAsync();
    }
}
