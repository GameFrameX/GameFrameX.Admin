using System.Linq.Expressions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Core.Service.Base;

/// <summary>经父记录归属的写入规则。调用者必须在同一事务内读取原行快照、核验旧新引用并完成写入；校验读到的父行由事务执行器在提交前以版本条件统一确认。不使用任何数据库锁，也不设置全局查询过滤器。</summary>
public static class ParentApplicationMutation
{
    /// <summary>明确列出经父表归属的实体，禁止按属性名推断平台实体的应用范围。</summary>
    public static bool Supports(Type type)
    {
        return type == typeof(GameAppAssetPackageVersionHistoryEntity)
               || type == typeof(GamePenaltyAppealEntity) || type == typeof(AdvertisementCallbackConfigEntity)
               || type == typeof(GameAdvertisementRewardEntity) || type == typeof(GameAppDeviceGroupRelationEntity)
               || type == typeof(GameAreaMergePlanEntity) || type == typeof(GameOnlineConfigRolloutEntity)
               || type == typeof(GameRedeemCodeChannelPlayerUsageEntity) || type == typeof(GameRedeemCodeUseRecordEntity)
               || type == typeof(GamePlayerAdvertisementEntity) || type == typeof(GamePlayerEntity) || type == typeof(GameWebShopOrderEntity);
    }

    /// <summary>读取未删除原行的快照，不持有数据库锁。父链与最终写入必须使用相同连接和事务；原行随后由调用方以版本条件更新，或经 <see cref="ParentSnapshots.Track"/> 登记后统一确认。</summary>
    /// <typeparam name="T">原行实体类型</typeparam>
    /// <param name="database">当前事务所在的数据库客户端</param>
    /// <param name="id">主键</param>
    /// <returns>原行快照</returns>
    public static async Task<T> RequireRowAsync<T>(ISqlSugarClient database, long id) where T : EntityBase, new()
    {
        if (database.Ado.Transaction == null)
        {
            throw new InvalidOperationException("Parent ownership requires a transaction.");
        }

        if (id <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var entity = await RowVersionGuard.ReadAsync<T>(database, id);
        if (entity == null || entity.IsDeleted == true)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return entity;
    }

    /// <summary>按权威父链核验实际应用；缺失、悬空及其他应用统一返回不存在。校验读到的父行登记到当前事务，提交前以版本条件确认其未被并发修改。</summary>
    /// <param name="database">当前事务所在的数据库客户端</param>
    /// <param name="entity">待写入的实体</param>
    /// <param name="applicationId">已确认的应用</param>
    public static async Task ValidateAsync(ISqlSugarClient database, object entity, long applicationId)
    {
        if (database.Ado.Transaction == null)
        {
            throw new InvalidOperationException("Parent ownership requires a transaction.");
        }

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
                if (value.AreaId > 0)
                {
                    await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                }

                break;
            case GamePlayerAdvertisementEntity value:
                await DirectAsync<GameAppPackageEntity>(database, value.PackageId, applicationId);
                if (value.AreaId > 0)
                {
                    await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                }

                break;
            case GameAppDeviceGroupRelationEntity value:
                await DirectAsync<GameAppDeviceEntity>(database, value.DeviceId, applicationId);
                await DirectAsync<GameAppDeviceGroupEntity>(database, value.DeviceGroupId, applicationId);
                break;
            case GameAreaMergePlanEntity value:
                var ids = new SortedSet<long> { value.TargetServerId };
                foreach (var text in value.SourceServerIds.Split(','))
                {
                    if (!long.TryParse(text, out var id) || id <= 0)
                    {
                        NotFound();
                    }

                    ids.Add(id);
                }

                foreach (var id in ids)
                {
                    await DirectAsync<GameAreaEntity>(database, id, applicationId);
                }

                break;
            case GameOnlineConfigRolloutEntity value:
                await DirectAsync<GameAreaEntity>(database, value.ServerId, applicationId);
                if (value.SegmentId > 0)
                {
                    await DirectAsync<GameOnlinePlayerSegmentEntity>(database, value.SegmentId, applicationId);
                }

                break;
            case GameRedeemCodeChannelPlayerUsageEntity value:
                await DirectAsync<GameRedeemCodeChannelEntity>(database, value.ChannelId, applicationId);
                await PlayerAsync(database, value.PlayerId, null, applicationId);
                break;
            case GameRedeemCodeUseRecordEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                await PlayerAsync(database, value.PlayerId, value.AreaId, applicationId);
                var code = await database.Queryable<GameRedeemCodeEntity>().Where(row => row.Code == value.Code
                                                                                         && row.ApplicationId == applicationId && (row.AreaId == value.AreaId || row.AreaId == 0) && row.IsDeleted == false)
                    .OrderBy(row => row.Id).FirstAsync();
                if (code == null)
                {
                    NotFound();
                }

                var currentCode = await DirectAsync<GameRedeemCodeEntity>(database, code!.Id, applicationId);
                if (currentCode.Code != value.Code || (currentCode.AreaId != 0 && currentCode.AreaId != value.AreaId))
                {
                    NotFound();
                }

                break;
            case GamePlayerEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                break;
            case GameWebShopOrderEntity value:
                await DirectAsync<GameAreaEntity>(database, value.AreaId, applicationId);
                await PlayerAsync(database, value.PlayerId, value.AreaId, applicationId);
                await DirectAsync<GameWebShopEntity>(database, value.GameShopId, applicationId);
                break;
            default:
                throw new InvalidOperationException("No parent ownership rule exists for this entity.");
        }
    }

    private static async Task PlayerAsync(ISqlSugarClient database, long id, long? areaId, long applicationId)
    {
        var player = await RequireRowAsync<GamePlayerEntity>(database, id);
        ParentSnapshots.Track(player);
        if (areaId.HasValue && player.AreaId != areaId.Value)
        {
            NotFound();
        }

        await DirectAsync<GameAreaEntity>(database, player.AreaId, applicationId);
    }

    private static async Task<T> DirectAsync<T>(ISqlSugarClient database, long id, long applicationId) where T : EntityBase, new()
    {
        var entity = await RequireRowAsync<T>(database, id);
        ParentSnapshots.Track(entity);
        if (ApplicationReader<T>.Read(entity) != applicationId || applicationId <= 0)
        {
            NotFound();
        }

        return entity;
    }

    private static class ApplicationReader<T>
    {
        internal static readonly Func<T, long> Read = Build();

        private static Func<T, long> Build()
        {
            var parameter = Expression.Parameter(typeof(T), "entity");
            return Expression.Lambda<Func<T, long>>(Expression.Property(parameter, ApplicationOwnedEntities.ApplicationIdentifierMember), parameter).Compile();
        }
    }

    private static void NotFound()
    {
        throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }
}