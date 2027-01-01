using System.Text.Json;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Client.Api.Integrations.Payment;

/// <summary>
/// 支付回调通过分包、订单、区服及角色的持久化关联确认应用归属；必须在回放或写入前调用。
/// </summary>
internal static class CommerceOwnership
{
    /// <summary>读取服务端回调上下文中的有效分包，不接受请求头覆盖路由。</summary>
    internal static async Task<GameAppPackageEntity?> CallbackPackageAsync(ISqlSugarClient db, HttpContext context)
    {
        var packageId = context.Items.TryGetValue(PublicCallbackRouteContext.ItemKey, out var callbackValue)
                        && callbackValue is PublicCallbackRouteContext callback ? callback.PackageId.GetValueOrDefault()
            : context.Request.RouteValues.TryGetValue(PublicCallbackRouteContext.PackageRouteKey, out var route)
              && long.TryParse(route?.ToString(), out var parsed) ? parsed
            : context.Items.TryGetValue(PaymentOptionSettingProvider.PackageIdKey, out var item)
              && long.TryParse(item?.ToString(), out parsed) ? parsed : 0;
        if (packageId <= 0)
        {
            return null;
        }

        return await db.Queryable<GameAppPackageEntity>().FirstAsync(x => x.Id == packageId && x.IsEnabled == true && x.IsDeleted == false && x.ApplicationId > 0);
    }

    /// <summary>订单的应用必须与验签分包及实际发货区服、角色一致，已完成订单也不能跨应用回放。</summary>
    internal static async Task<bool> OrderMatchesAsync(ISqlSugarClient db, HttpContext context, GamePlayerOrderEntity? order)
    {
        if (order == null || order.ApplicationId <= 0)
        {
            return false;
        }

        var package = await CallbackPackageAsync(db, context);
        if (package == null || package.ApplicationId != order.ApplicationId)
        {
            return false;
        }

        // 订单来源必须在登记时获权。后续换母包或增设子包均不能改写旧授权。
        if (order.PayChannel is "apple" or "xsolla")
        {
            if (package.Id != order.EffectivePackageId || order.SourcePackageId <= 0)
            {
                return false;
            }

            if (order.SourcePackageId != package.Id && !await IsRegisteredChildAsync(db, order))
            {
                LogHelper.Warning($"应用级回调来源未获登记授权，订单 {order.Id}");
                return false;
            }
        }
        else
        {
            if (package.Id != order.SourcePackageId)
            {
                return false;
            }
        }

        if (context.Items[typeof(CallbackVersions)] is CallbackVersions proof && !proof.Matches(order))
        {
            return false;
        }

        if (order.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid && order.ExpiresAt > 0 &&
            order.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return false;
        }

        return await OrderFactsMatchAsync(db, order);
    }

    private static async Task<bool> IsRegisteredChildAsync(ISqlSugarClient db, GamePlayerOrderEntity order)
    {
        if (order.PaymentConfigVersionId is not > 0)
        {
            return false;
        }

        var sandbox = order.IsSandbox == true;
        var snapshot = await db.Queryable<GamePaymentConfigVersionEntity>().ClearFilter()
            .Where(v => v.Id == order.PaymentConfigVersionId && v.ApplicationId == order.ApplicationId &&
                        v.PackageId == order.EffectivePackageId && v.PayChannel == order.PayChannel &&
                        v.IsSandbox == sandbox && v.RevokedTime == null)
            .Select(v => v.AuthorizedChildPackageIdsJson).FirstAsync();
        if (string.IsNullOrWhiteSpace(snapshot))
        {
            return false;
        }

        try
        {
            if (JsonHelper.Deserialize<long[]>(snapshot, JsonSerializerOptions.Default)?.Contains(order.SourcePackageId) != true)
            {
                return false;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return await db.Queryable<GameAppPackageEntity>().ClearFilter().AnyAsync(p =>
            p.Id == order.SourcePackageId && p.ApplicationId == order.ApplicationId);
    }

    /// <summary>核验已持久化订单的应用、区服、角色和全局账号关联，拒绝孤立或冲突的历史记录。</summary>
    internal static async Task<bool> OrderFactsMatchAsync(ISqlSugarClient db, GamePlayerOrderEntity? order)
    {
        if (order == null || order.ApplicationId <= 0 || !long.TryParse(order.PlayerId, out var playerId))
        {
            return false;
        }

        var area = await db.Queryable<GameAreaEntity>().FirstAsync(x => x.Id == order.AreaId && x.IsDeleted == false);
        var player = await db.Queryable<GamePlayerEntity>().FirstAsync(x => x.Id == playerId && x.IsDeleted == false);
        return area != null && area.ApplicationId == order.ApplicationId
                            && player != null && player.AreaId == area.Id
                            && player.UserId.ToString() == order.AccountId;
    }
}