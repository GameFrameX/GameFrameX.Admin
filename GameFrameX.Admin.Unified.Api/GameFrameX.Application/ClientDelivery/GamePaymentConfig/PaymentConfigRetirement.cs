using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig;

/// <summary>仅移除运营入口，保留所有历史版本。未完结的原单包含继承此配置的子包订单。</summary>
internal static class PaymentConfigRetirement
{
    internal static async Task RetireAsync(ISqlSugarClient db, long applicationId, long packageId, long? configId, long? rowVersion)
    {
        var query = db.Queryable<GamePaymentConfigEntity>().ClearFilter()
            .Where(c => c.ApplicationId == applicationId && c.PackageId == packageId && c.IsDeleted == false);
        if (configId.HasValue)
        {
            query = query.Where(c => c.Id == configId);
        }

        var configs = await query.ToListAsync();
        if (configId.HasValue && configs.Count != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        foreach (var config in configs)
        {
            if (rowVersion.HasValue && config.RowVersion != rowVersion)
            {
                throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
            }

            var active = await db.Queryable<GamePlayerOrderEntity>().ClearFilter().AnyAsync(o =>
                o.ApplicationId == applicationId && o.EffectivePackageId == packageId &&
                o.Status != GamePlayerOrderStatusEnum.Completed && o.Status != GamePlayerOrderStatusEnum.Voided && o.Status != GamePlayerOrderStatusEnum.Refunded &&
                SqlFunc.Subqueryable<GamePaymentConfigVersionEntity>().Where(v => v.Id == o.PaymentConfigVersionId && v.ConfigId == config.Id).Any());
            if (active)
            {
                throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
            }

            var changed = await db.Updateable<GamePaymentConfigEntity>().SetColumns(c => c.IsDeleted == true)
                .Where(c => c.Id == config.Id && c.ApplicationId == applicationId && c.IsDeleted == false &&
                            c.CurrentVersionId == config.CurrentVersionId).EnableDiffLogEvent().ExecuteCommandAsync();
            if (changed != 1)
            {
                throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
            }
        }
    }
}