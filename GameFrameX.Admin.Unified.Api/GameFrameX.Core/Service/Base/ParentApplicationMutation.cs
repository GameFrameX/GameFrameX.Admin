using System.Linq.Expressions;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Core.Service.Base;

/// <summary>经父记录归属的写入规则。调用者必须在同一事务内锁定原行、核验旧新引用并完成写入；不设置全局查询过滤器。</summary>
public static class ParentApplicationMutation
{
    /// <summary>明确列出经父表归属的实体，禁止按属性名推断平台实体的应用范围。</summary>
    public static bool Supports(Type type) => type == typeof(GameAppAssetPackageVersionHistoryEntity)
        || type == typeof(GamePenaltyAppealEntity) || type == typeof(AdvertisementCallbackConfigEntity)
        || type == typeof(GameAdvertisementRewardEntity) || type == typeof(GameAppDeviceGroupRelationEntity)
        || type == typeof(GameAreaMergePlanEntity) || type == typeof(GameOnlineConfigRolloutEntity)
        || type == typeof(GameRedeemCodeChannelRoleUsageEntity) || type == typeof(GameRedeemCodeUseRecordEntity)
        || type == typeof(GameRoleAdvertisementEntity) || type == typeof(GameRoleEntity) || type == typeof(GameWebShopOrderEntity);

    /// <summary>锁定未删除原行。父链与最终写入必须使用相同连接和事务，锁一直持有至提交或回滚。</summary>
    public static async Task<T> LockAsync<T>(ISqlSugarClient database, long id) where T : EntityBase, new()
    {
        if (database.Ado.Transaction == null) { throw new InvalidOperationException("Parent ownership requires a transaction."); }
        if (id <= 0) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var entity = await IdentityRowLock.AcquireAsync<T>(database, id);
        if (entity == null || entity.IsDeleted == true) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        return entity;
    }

    /// <summary>按权威父链核验实际应用并锁定所有参与归属的父记录；缺失、悬空及其他应用统一返回不存在。</summary>
    public static async Task ValidateAsync(ISqlSugarClient database, object entity, long applicationId)
    {
        switch (entity)
        {
            case GameAppAssetPackageVersionHistoryEntity value:
                await DirectAsync<GameAppAssetPackageVersionEntity>(database, value.VersionId, applicationId);
                break;
            case GamePenaltyAppealEntity value:
                await DirectAsync<GamePenaltyEntity>(database, value.PenaltyId, applicationId);
                break;
            case AdvertisementCallbackConfigEntity value:
                await DirectAsync<GameAppPackageEntity>(database, value.PackageId, applicationId);
                break;
            case GameAdvertisementRewardEntity value:
                await DirectAsync<GameAppPackageEntity>(database, value.PackageId, applicationId);
                if (value.AreaId > 0) { await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId); }
                break;
            case GameRoleAdvertisementEntity value:
                await DirectAsync<GameAppPackageEntity>(database, value.PackageId, applicationId);
                if (value.AreaId > 0) { await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId); }
                break;
            case GameAppDeviceGroupRelationEntity value:
                await DirectAsync<GameAppDeviceEntity>(database, value.DeviceId, applicationId);
                await DirectAsync<GameAppDeviceGroupEntity>(database, value.DeviceGroupId, applicationId);
                break;
            case GameAreaMergePlanEntity value:
                var ids = new SortedSet<long> { value.TargetServerId };
                foreach (var text in value.SourceServerIds.Split(','))
                {
                    if (!long.TryParse(text, out var id) || id <= 0) { NotFound(); }
                    ids.Add(id);
                }
                foreach (var id in ids) { await DirectAsync<GameAreaEntity>(database, id, applicationId); }
                break;
            case GameOnlineConfigRolloutEntity value:
                await DirectAsync<GameAreaEntity>(database, value.ServerId, applicationId);
                if (value.SegmentId > 0) { await DirectAsync<GameOnlinePlayerSegmentEntity>(database, value.SegmentId, applicationId); }
                break;
            case GameRedeemCodeChannelRoleUsageEntity value:
                await DirectAsync<GameRedeemCodeChannelEntity>(database, value.ChannelId, applicationId);
                await RoleAsync(database, value.RoleId, null, applicationId);
                break;
            case GameRedeemCodeUseRecordEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                await RoleAsync(database, value.PlayerId, value.AreaId, applicationId);
                var code = await database.Queryable<GameRedeemCodeEntity>().Where(row => row.Code == value.Code
                    && row.ApplicationId == applicationId && (row.AreaId == value.AreaId || row.AreaId == 0) && row.IsDeleted == false)
                    .OrderBy(row => row.Id).FirstAsync();
                if (code == null) { NotFound(); }
                var lockedCode = await DirectAsync<GameRedeemCodeEntity>(database, code!.Id, applicationId);
                if (lockedCode.Code != value.Code || lockedCode.AreaId != 0 && lockedCode.AreaId != value.AreaId) { NotFound(); }
                break;
            case GameRoleEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                break;
            case GameWebShopOrderEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                await RoleAsync(database, value.RoleId, value.AreaId, applicationId);
                await DirectAsync<GameWebShopEntity>(database, value.GameShopId, applicationId);
                break;
            default:
                throw new InvalidOperationException("No parent ownership rule exists for this entity.");
        }
    }

    private static async Task RoleAsync(ISqlSugarClient database, long id, long? areaId, long applicationId)
    {
        var role = await LockAsync<GameRoleEntity>(database, id);
        if (areaId.HasValue && role.AreaId != areaId.Value) { NotFound(); }
        await DirectAsync<GameAreaEntity>(database, role.AreaId, applicationId);
    }

    private static async Task<T> DirectAsync<T>(ISqlSugarClient database, long id, long applicationId) where T : EntityBase, new()
    {
        var entity = await LockAsync<T>(database, id);
        if (ApplicationReader<T>.Read(entity) != applicationId || applicationId <= 0) { NotFound(); }
        return entity;
    }

    private static class ApplicationReader<T>
    {
        internal static readonly Func<T, long> Read = Build();
        private static Func<T, long> Build()
        {
            var parameter = Expression.Parameter(typeof(T), "entity");
            return Expression.Lambda<Func<T, long>>(Expression.Property(parameter, GameFrameX.Core.SqlSugar.OwnershipMigration.OwnershipMigrationSchema.ApplicationIdentifierMember), parameter).Compile();
        }
    }

    private static void NotFound() => throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
}
