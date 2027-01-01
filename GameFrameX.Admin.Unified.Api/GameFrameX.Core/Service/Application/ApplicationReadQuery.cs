using System.Linq.Expressions;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Foundation.Orm.Entity.Filter;
using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Core.Service.Application;

/// <summary>只读实体归属白名单。所有条件由 SqlSugar 在分页、计数和聚合前执行，不修改连接的全局过滤器。</summary>
public static class ApplicationReadQuery
{
    /// <summary>仅识别已明确直接归属、父链及应用玩家集合的实体；混合表由各自入口显式分域。</summary>
    public static bool Supports(Type type)
    {
        return (ApplicationOwnedEntities.DirectEntityTypes.Contains(type)
                && !ApplicationOwnedEntities.AuditEntityTypes.Contains(type))
               || ParentApplicationMutation.Supports(type) || type == typeof(GameUserEntity) || type == typeof(GameAppPlayerProfileEntity);
    }

    /// <summary>把已授权应用范围加在实体查询上；未知实体拒绝，不根据同名属性推断平台、审计或混合表归属。</summary>
    /// <param name="query">实体查询。</param>
    /// <param name="applicationId">已授权目标应用标识。</param>
    /// <param name="includeDisabled">管理列表、详情与导出读路径设为 <c>true</c> 以清除启用状态过滤器（仍严格保留软删过滤）；下拉选择器保持 <c>false</c>。</param>
    public static ISugarQueryable<T> Apply<T>(ISugarQueryable<T> query, long applicationId, bool includeDisabled = false) where T : EntityBase, new()
    {
        if (applicationId <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        if (includeDisabled)
            // 区服也支持按具体实体注册启用过滤器；其他实体保留其独立的数据范围过滤器。
        {
            query = typeof(T) == typeof(GameAreaEntity)
                ? query.ClearFilter<ISafeEnabledFilter, GameAreaEntity>()
                : query.ClearFilter<ISafeEnabledFilter>();
        }

        query = query.Where(row => row.IsDeleted == false);
        if ((ApplicationOwnedEntities.DirectEntityTypes.Contains(typeof(T)) && !ApplicationOwnedEntities.AuditEntityTypes.Contains(typeof(T)))
            || typeof(T) == typeof(GameAppPlayerProfileEntity))
        {
            var row = Expression.Parameter(typeof(T), "row");
            return query.Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Property(row, ApplicationOwnedEntities.ApplicationIdentifierMember), Expression.Constant(applicationId)), row));
        }

        if (typeof(T) == typeof(GamePlayerEntity))
        {
            return Cast<GamePlayerEntity>(row => SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(GameUserEntity))
        {
            return Cast<GameUserEntity>(row => SqlFunc.Subqueryable<GameAppPlayerProfileEntity>().Where(profile => profile.UserId == row.Id && profile.ApplicationId == applicationId && profile.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(GameAppAssetPackageVersionHistoryEntity))
        {
            return Cast<GameAppAssetPackageVersionHistoryEntity>(row => SqlFunc.Subqueryable<GameAppAssetPackageVersionEntity>().Where(parent => parent.Id == row.VersionId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(GamePenaltyAppealEntity))
        {
            return Cast<GamePenaltyAppealEntity>(row => SqlFunc.Subqueryable<GamePenaltyEntity>().Where(parent => parent.Id == row.PenaltyId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(AdvertisementCallbackConfigEntity))
        {
            return Cast<AdvertisementCallbackConfigEntity>(row => SqlFunc.Subqueryable<GameAppPackageEntity>().Where(parent => parent.Id == row.PackageId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(GameAdvertisementRewardEntity))
        {
            return Cast<GameAdvertisementRewardEntity>(row => SqlFunc.Subqueryable<GameAppPackageEntity>().Where(parent => parent.Id == row.PackageId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any()
                                                              && (row.AreaId <= 0 || SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()));
        }

        if (typeof(T) == typeof(GamePlayerAdvertisementEntity))
        {
            return Cast<GamePlayerAdvertisementEntity>(row => SqlFunc.Subqueryable<GameAppPackageEntity>().Where(parent => parent.Id == row.PackageId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any()
                                                              && (row.AreaId <= 0 || SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()));
        }

        if (typeof(T) == typeof(GameAppDeviceGroupRelationEntity))
        {
            return Cast<GameAppDeviceGroupRelationEntity>(row => SqlFunc.Subqueryable<GameAppDeviceEntity>().Where(parent => parent.Id == row.DeviceId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any()
                                                                 && SqlFunc.Subqueryable<GameAppDeviceGroupEntity>().Where(parent => parent.Id == row.DeviceGroupId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any());
        }

        if (typeof(T) == typeof(GameOnlineConfigRolloutEntity))
        {
            return Cast<GameOnlineConfigRolloutEntity>(row => SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.ServerId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()
                                                              && (row.SegmentId <= 0 || SqlFunc.Subqueryable<GameOnlinePlayerSegmentEntity>().Where(parent => parent.Id == row.SegmentId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any()));
        }

        if (typeof(T) == typeof(GameRedeemCodeChannelPlayerUsageEntity))
        {
            return Cast<GameRedeemCodeChannelPlayerUsageEntity>(row => SqlFunc.Subqueryable<GameRedeemCodeChannelEntity>().Where(parent => parent.Id == row.ChannelId && parent.ApplicationId == applicationId && parent.IsDeleted == false).Any()
                                                                       && SqlFunc.Subqueryable<GamePlayerEntity>().InnerJoin<GameAreaEntity>((player, area) => player.AreaId == area.Id).Where((player, area) => player.Id == row.PlayerId && player.IsDeleted == false && area.IsDeleted == false && area.ApplicationId == applicationId).Any());
        }

        if (typeof(T) == typeof(GameRedeemCodeUseRecordEntity))
        {
            return Cast<GameRedeemCodeUseRecordEntity>(row => SqlFunc.Subqueryable<GamePlayerEntity>().InnerJoin<GameAreaEntity>((player, area) => player.AreaId == area.Id).Where((player, area) => player.Id == row.PlayerId && player.AreaId == row.AreaId && player.IsDeleted == false && area.IsDeleted == false && area.ApplicationId == applicationId).Any()
                                                              && SqlFunc.Subqueryable<GameRedeemCodeEntity>().Where(code => code.Code == row.Code && code.ApplicationId == applicationId && code.IsDeleted == false && (code.AreaId == 0 || code.AreaId == row.AreaId)).Any());
        }

        if (typeof(T) == typeof(GameWebShopOrderEntity))
        {
            return Cast<GameWebShopOrderEntity>(row => SqlFunc.Subqueryable<GamePlayerEntity>().InnerJoin<GameAreaEntity>((player, area) => player.AreaId == area.Id).Where((player, area) => player.Id == row.PlayerId && player.AreaId == row.AreaId && player.IsDeleted == false && area.IsDeleted == false && area.ApplicationId == applicationId).Any()
                                                       && SqlFunc.Subqueryable<GameWebShopEntity>().Where(shop => shop.Id == row.GameShopId && shop.ApplicationId == applicationId && shop.IsDeleted == false).Any());
        }

        // 每个逗号分隔项必须对应本应用有效区服；空项、重复项和悬空项均不能被当作有效父链。
        if (typeof(T) == typeof(GameAreaMergePlanEntity))
        {
            return Cast<GameAreaMergePlanEntity>(row =>
                SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.TargetServerId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()
                && row.SourceServerIds != null && row.SourceServerIds != ""
                && SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.ApplicationId == applicationId && area.IsDeleted == false && SqlFunc.SplitIn(row.SourceServerIds, area.Id.ToString())).Count()
                == SqlFunc.Length(row.SourceServerIds) - SqlFunc.Length(SqlFunc.Replace(row.SourceServerIds, ",", "")) + 1);
        }

        throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);

        ISugarQueryable<T> Cast<TActual>(Expression<Func<TActual, bool>> predicate) where TActual : EntityBase, new()
        {
            return (ISugarQueryable<T>)(object)((ISugarQueryable<TActual>)(object)query).Where(predicate);
        }
    }
}