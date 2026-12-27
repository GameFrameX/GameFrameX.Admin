using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>订单内容到道具快照的唯一读取口。所有订单的 Content 都必须是奖励快照（PlayerCreateOrderResponse）。</summary>
public static class FulfillmentItems
{
    /// <summary>读取道具快照；内容为空或不是奖励快照形态时抛出原因码，由调用方转人工。</summary>
    public static List<PropertyItemResponse> Read(GameOrderEntity order)
    {
        if (string.IsNullOrWhiteSpace(order.Content))
        {
            throw new FulfillmentException("grant-spec-invalid", "订单内容为空");
        }

        PlayerCreateOrderResponse snapshot;
        try
        {
            snapshot = JsonHelper.Deserialize<PlayerCreateOrderResponse>(order.Content)
                       ?? throw new FulfillmentException("grant-spec-invalid", "订单内容解析失败");
        }
        catch (Exception exception) when (exception is not FulfillmentException)
        {
            throw new FulfillmentException("grant-spec-invalid", "订单内容不是奖励快照");
        }

        if (snapshot.RewardsItem == null || snapshot.RewardsItem.Count == 0 || snapshot.RewardsItem.Any(item => item == null || item.Count <= 0))
        {
            throw new FulfillmentException("grant-spec-invalid", "订单奖励为空");
        }

        return snapshot.RewardsItem!;
    }

    /// <summary>账本行道具明细列的规范化 JSON。</summary>
    public static string ToJson(List<PropertyItemResponse> items)
    {
        return JsonHelper.Serialize(items, JsonSerializerOptionsProvider.Embedded);
    }

    /// <summary>角色是否可发放：角色必须存在、未删除、属于订单区服，且其账号与订单账号一致。返回角色主键。</summary>
    public static async Task<long> RequireRoleAsync(ISqlSugarClient database, GameOrderEntity order)
    {
        if (!long.TryParse(order.PlayerId, out var playerId) || !long.TryParse(order.AccountId, out var accountId))
        {
            throw new FulfillmentException("target-invalid", "角色或账号标识无效");
        }

        var role = await database.Queryable<GameRoleEntity>()
            .FirstAsync(row => row.Id == playerId && row.AreaId == order.AreaId && row.UserId == accountId && row.IsDeleted == false);
        if (role == null)
        {
            throw new FulfillmentException("target-invalid", "角色不存在或不属于订单账号");
        }

        return playerId;
    }

    /// <summary>区服必须存在、未删除、属于订单应用且配置了合法的游戏服 HTTP 根地址。</summary>
    public static async Task<GameAreaEntity> RequireAreaAsync(ISqlSugarClient database, GameOrderEntity order)
    {
        var area = await database.Queryable<GameAreaEntity>().FirstAsync(row => row.Id == order.AreaId && row.ApplicationId == order.ApplicationId && row.ApplicationId > 0 && row.IsDeleted == false);
        if (area == null || string.IsNullOrWhiteSpace(area.HttpManageUrl)
            || !Uri.TryCreate(area.HttpManageUrl.Trim(), UriKind.Absolute, out var root)
            || (root.Scheme != Uri.UriSchemeHttp && root.Scheme != Uri.UriSchemeHttps))
        {
            throw new FulfillmentException("target-invalid", "区服不存在或未配置游戏服地址");
        }

        return area;
    }
}
