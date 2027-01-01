using System.Linq.Expressions;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Application.GmCenter;

/// <summary>运营写入的关联完整性校验。权限统一委托公共授权入口，全部关联通过后调用方才可写入或下发。</summary>
internal static class OperationsApplicationReferences
{
    /// <summary>校验请求动作与应用，并完整检查运营对象引用，返回已授权的应用。</summary>
    internal static async Task<long> ValidateAsync(ISqlSugarClient database, object entity, string route)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(database, route);
        await ValidateAsync(database, entity, applicationId);
        return applicationId;
    }

    /// <summary>检查已授权应用内的分类、玩家、区服及奖励关联；不允许截取批次中的有效子集。</summary>
    internal static async Task ValidateAsync(ISqlSugarClient database, object entity, long applicationId)
    {
        switch (entity)
        {
            case GameCommodityEntity value:
                await CatalogueAsync(database, value.CategoryId, applicationId);
                break;
            case GameGoodsEntity value:
                await CatalogueAsync(database, value.ClassifyId, applicationId);
                break;
            case GameWebShopEntity value:
                await ItemsAsync(database, value.ItemJson, applicationId);
                break;
            case GameRedeemCodeEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                if (value.ChannelId > 0 && !await database.Queryable<GameRedeemCodeChannelEntity>()
                        .AnyAsync(u => u.Id == value.ChannelId && u.ApplicationId == applicationId && u.IsDeleted == false))
                {
                    NotFound();
                }

                await ItemsAsync(database, value.Contents, applicationId);
                break;
            case GameMailTemplateEntity value:
                if (value.CategoryId > 0 && !await database.Queryable<GameMailTemplateCategoryEntity>()
                        .AnyAsync(u => u.Id == value.CategoryId && u.ApplicationId == applicationId && u.IsDeleted == false))
                {
                    NotFound();
                }

                await ItemsAsync(database, value.DefaultAttachmentsJson, applicationId);
                break;
            case GameRewardTemplateEntity value:
                if (!await database.Queryable<GameRewardTemplateGroupEntity>()
                        .AnyAsync(u => u.Id == value.GroupId && u.ApplicationId == applicationId && u.IsDeleted == false))
                {
                    NotFound();
                }

                await ItemsAsync(database, value.RewardItemsJson, applicationId);
                break;
            case GameAnnouncementEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                break;
            case GameBannerAnnouncementEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                break;
            case GamePlayerEntity value:
                await AreaAsync(database, value.AreaId, applicationId);
                await ProfileAsync(database, value.UserId, applicationId);
                break;
            case GamePlayerOrderEntity value:
                await OrderAsync(database, value, applicationId);
                break;
            case GamePlayerOrderFulfillmentEntity value:
                var order = await database.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == value.OrderId
                                                                                              && u.ApplicationId == applicationId && u.IsDeleted == false);
                if (order == null)
                {
                    NotFound();
                }

                await OrderAsync(database, order!, applicationId);
                break;
            case GameRedeemCodeUseRecordEntity value:
                await AreaAsync(database, value.AreaId, applicationId);
                await PlayerAsync(database, value.PlayerId, value.AreaId, applicationId);
                if (!await database.Queryable<GameRedeemCodeEntity>().AnyAsync(u => u.Code == value.Code
                                                                                    && u.ApplicationId == applicationId && (u.AreaId == value.AreaId || u.AreaId == 0) && u.IsDeleted == false))
                {
                    NotFound();
                }

                break;
            case GameWebShopOrderEntity value:
                await AreaAsync(database, value.AreaId, applicationId);
                await PlayerAsync(database, value.PlayerId, value.AreaId, applicationId);
                if (!await database.Queryable<GameWebShopEntity>().AnyAsync(u => u.Id == value.GameShopId
                                                                                 && u.ApplicationId == applicationId && u.IsDeleted == false))
                {
                    NotFound();
                }

                break;
            case GamePenaltyEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                await TargetAsync(database, value.TargetType, value.TargetId, value.AreaId, applicationId);
                if (value.SourceReportId > 0 && !await database.Queryable<GameReportEntity>().AnyAsync(u => u.Id == value.SourceReportId
                                                                                                            && u.ApplicationId == applicationId && u.IsDeleted == false))
                {
                    NotFound();
                }

                break;
            case GameAntiCheatEventEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                await TargetAsync(database, (PenaltyTargetTypeEnum)value.TargetType, value.TargetId, value.AreaId, applicationId);
                break;
            case GameReportEntity value:
                await OptionalAreaAsync(database, value.AreaId, applicationId);
                if (value.ReporterId > 0)
                {
                    await ProfileAsync(database, value.ReporterId, applicationId);
                }

                await TargetAsync(database, value.TargetType, value.TargetId, value.AreaId, applicationId);
                if (value.ResultPenaltyId > 0)
                {
                    await PenaltyAsync(database, value.ResultPenaltyId.Value, applicationId);
                }

                break;
            case GamePenaltyAppealEntity value:
                await PenaltyAsync(database, value.PenaltyId, applicationId);
                break;
        }
    }

    internal static async Task AreaAsync(ISqlSugarClient database, long areaId, long applicationId)
    {
        if (!await ApplicationResourceQuery.ContainsAreaAsync(database, applicationId, areaId))
        {
            NotFound();
        }
    }

    private static Task OptionalAreaAsync(ISqlSugarClient database, long? areaId, long applicationId)
    {
        return areaId is > 0 ? AreaAsync(database, areaId.Value, applicationId) : Task.CompletedTask;
    }

    private static async Task CatalogueAsync(ISqlSugarClient database, long id, long applicationId)
    {
        if (id > 0 && !await database.Queryable<GameGoodsCatalogueEntity>().AnyAsync(u => u.Id == id
                                                                                          && u.ApplicationId == applicationId && u.IsDeleted == false))
        {
            NotFound();
        }
    }

    internal static async Task ProfileAsync(ISqlSugarClient database, long userId, long applicationId)
    {
        if (!await database.Queryable<GameAppPlayerProfileEntity>().AnyAsync(u => u.UserId == userId && u.ApplicationId == applicationId))
        {
            NotFound();
        }
    }

    internal static async Task PlayerAsync(ISqlSugarClient database, long playerId, long? areaId, long applicationId)
    {
        var player = await database.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == playerId && u.IsDeleted == false);
        if (player == null || (areaId is > 0 && player.AreaId != areaId))
        {
            NotFound();
        }

        await AreaAsync(database, player!.AreaId, applicationId);
    }

    internal static async Task PenaltyAsync(ISqlSugarClient database, long penaltyId, long applicationId)
    {
        if (!await database.Queryable<GamePenaltyEntity>().AnyAsync(u => u.Id == penaltyId
                                                                         && u.ApplicationId == applicationId && u.IsDeleted == false))
        {
            NotFound();
        }
    }

    private static async Task TargetAsync(ISqlSugarClient database, PenaltyTargetTypeEnum type, string targetId, long? areaId, long applicationId)
    {
        if (type == PenaltyTargetTypeEnum.Account || type == PenaltyTargetTypeEnum.Player)
        {
            if (!long.TryParse(targetId, out var id))
            {
                NotFound();
            }

            if (type == PenaltyTargetTypeEnum.Account)
            {
                await ProfileAsync(database, id, applicationId);
            }
            else
            {
                await PlayerAsync(database, id, areaId, applicationId);
            }
        }
    }

    /// <summary>发货前验证订单、区服、角色与商品的实际应用，避免先写待发账本再发现跨应用关联。</summary>
    internal static async Task OrderAsync(ISqlSugarClient database, GamePlayerOrderEntity order, long applicationId)
    {
        ApplicationMutationGuard.RequireSameApplication(applicationId, order.ApplicationId);
        if (order.AreaId > 0)
        {
            await AreaAsync(database, order.AreaId, applicationId);
            if (!long.TryParse(order.PlayerId, out var playerId))
            {
                NotFound();
            }

            await PlayerAsync(database, playerId, order.AreaId, applicationId);
        }
    }

    /// <summary>按道具行 Id 或配置 Id 校验完整奖励数组，跨应用项和未知项整批拒绝。</summary>
    internal static async Task ItemsAsync(ISqlSugarClient database, string? json, long applicationId)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        var items = JsonHelper.Deserialize<List<GamePropItem>>(json);
        if (items == null || items.Any(item => item == null))
        {
            NotFound();
        }

        var ids = items.Where(u => u.Id > 0).Select(u => u.Id).Distinct().ToList();
        var configIds = items.Where(u => u.Id <= 0).Select(u => u.ItemId).Distinct().ToList();
        if (configIds.Any(id => id <= 0))
        {
            NotFound();
        }

        var goods = await database.Queryable<GameGoodsEntity>().Where(u => u.ApplicationId == applicationId && u.IsDeleted == false
                                                                                                            && (ids.Contains(u.Id) || configIds.Contains(u.ConfigId))).ToListAsync();
        if (ids.Any(id => !goods.Any(u => u.Id == id)) || configIds.Any(id => !goods.Any(u => u.ConfigId == id)))
        {
            NotFound();
        }
    }

    /// <summary>经父记录归属的编辑同时固定旧父记录和主键；校验新关联后保留原审计字段并执行乐观锁更新。</summary>
    internal static async Task UpdateParentScopedAsync<TEntity, TInput>(ISqlSugarClient database, TEntity entity, TInput input,
        long applicationId, Expression<Func<TEntity, bool>> target)
        where TEntity : EntityBase, new() where TInput : ICrudUpdateRequest
    {
        input.RowVersion ??= entity.RowVersion;
        input.Adapt(entity);
        await ValidateAsync(database, entity, applicationId);
        RequireSingleRow(await database.Updateable(entity).AS().Where(target)
            .ExecuteAuditedUpdateAsync());
    }

    /// <summary>经父记录归属的删除固定已校验的旧父记录，沿用仓储假删除审计与乐观锁规则。</summary>
    internal static async Task DeleteParentScopedAsync<TEntity>(ISqlSugarClient database, TEntity entity,
        BaseDeleteRequest input, Expression<Func<TEntity, bool>> target) where TEntity : EntityBase, new()
    {
        entity.RowVersion = input.RowVersion ?? entity.RowVersion;
        RequireSingleRow(await database.FakeDeleteAsync(entity, target));
    }

    /// <summary>应用条件更新必须实际命中单条目标，记录消失或归属改变不能被当作成功。</summary>
    internal static void RequireSingleRow(int count)
    {
        if (count != 1)
        {
            NotFound();
        }
    }

    private static void NotFound()
    {
        throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }
}