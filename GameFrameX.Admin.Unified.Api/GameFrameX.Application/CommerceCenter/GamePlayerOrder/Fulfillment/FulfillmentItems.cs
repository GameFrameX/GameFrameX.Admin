using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>发放和退款扣除直接读取建单时保存的奖励快照，不再查询商品配置。</summary>
public static class FulfillmentItems
{
    /// <summary>类型化发放的 <see cref="GamePlayerOrderRewardSnapshot.GrantKind"/> 取值：道具由游戏服按 GrantSpec 规格在目录中定位，快照允许没有 RewardsItem。</summary>
    public const string TypedGrantKind = "typed";

    /// <summary>
    /// 读取道具快照；内容为空、奖励结构或道具数据无效时抛出原因码，由调用方转人工。
    /// 唯一例外：类型化发放（<see cref="TypedGrantKind"/>）允许 RewardsItem 为空，返回空列表并以 <c>[]</c> 投递。
    /// </summary>
    public static List<PropertyItemResponse> Read(GamePlayerOrderEntity order)
    {
        if (string.IsNullOrWhiteSpace(order.Content))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容为空");
        }

        GamePlayerOrderRewardSnapshot snapshot;
        try
        {
            snapshot = JsonHelper.Deserialize<GamePlayerOrderRewardSnapshot>(order.Content)
                       ?? throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容解析失败");
        }
        catch (Exception exception) when (exception is not FulfillmentException)
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容不是奖励快照");
        }

        var noRewards = snapshot.RewardsItem == null || snapshot.RewardsItem.Count == 0;
        if ((noRewards && !IsTyped(snapshot)) || (!noRewards && snapshot.RewardsItem!.Any(item => item == null || item.Id <= 0 || item.Count <= 0)))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单奖励为空或道具编号无效");
        }

        return noRewards ? new List<PropertyItemResponse>() : snapshot.RewardsItem!;
    }

    /// <summary>快照是否为类型化发放。</summary>
    public static bool IsTyped(GamePlayerOrderRewardSnapshot snapshot)
    {
        return string.Equals(snapshot.GrantKind?.Trim(), TypedGrantKind, StringComparison.Ordinal);
    }

    /// <summary>意图的道具摘要：对账本行道具明细的规范 JSON 取 SHA-256，随发放 / 核对请求发往游戏服并由回执回显；只有回显一致的回执才算与意图匹配。</summary>
    public static string DigestOf(List<PropertyItemResponse> items)
    {
        return GamePlayerOrderCanonicalJson.Sha256Hex(ToJson(items));
    }

    /// <summary>账本行道具明细列的规范化 JSON。</summary>
    public static string ToJson(List<PropertyItemResponse> items)
    {
        return JsonHelper.Serialize(items, JsonSerializerOptionsProvider.Embedded);
    }

    /// <summary>角色是否可发放：角色必须存在、未删除、属于订单区服，且其账号与订单账号一致。返回角色主键。</summary>
    public static async Task<long> RequirePlayerAsync(ISqlSugarClient database, GamePlayerOrderEntity order)
    {
        if (!long.TryParse(order.PlayerId, out var playerId) || !long.TryParse(order.AccountId, out var accountId))
        {
            throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "角色或账号标识无效");
        }

        var player = await database.Queryable<GamePlayerEntity>()
            .FirstAsync(row => row.Id == playerId && row.AreaId == order.AreaId && row.UserId == accountId && row.IsDeleted == false);
        if (player == null)
        {
            throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "角色不存在或不属于订单账号");
        }

        return playerId;
    }

    /// <summary>区服必须存在、未删除、属于订单应用且配置了合法的游戏服 HTTP 根地址。</summary>
    public static async Task<GameAreaEntity> RequireAreaAsync(ISqlSugarClient database, GamePlayerOrderEntity order)
    {
        return await FindGameServerAreaAsync(database, order)
               ?? throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "区服不存在或未配置游戏服地址");
    }

    /// <summary>
    /// 订单是否配置了游戏服：区服存在、未删除、属于订单应用且配置了合法的 HTTP 根地址。这是「会走数字游戏服协议」的唯一判别——
    /// 只有满足该条件，投递器才会经 <see cref="FulfillmentClient"/> 发出 req_player_send_item / req_player_refund_order；
    /// 无服业务或其他不走该协议的订单在这里返回 false，其 string 商品编号不做数字校验。
    /// </summary>
    public static async Task<bool> HasGameServerAsync(ISqlSugarClient database, GamePlayerOrderEntity order)
    {
        return await FindGameServerAreaAsync(database, order) != null;
    }

    private static async Task<GameAreaEntity?> FindGameServerAreaAsync(ISqlSugarClient database, GamePlayerOrderEntity order)
    {
        var area = await database.Queryable<GameAreaEntity>().FirstAsync(row => row.Id == order.AreaId && row.ApplicationId == order.ApplicationId && row.ApplicationId > 0 && row.IsDeleted == false);
        if (area == null || string.IsNullOrWhiteSpace(area.HttpManageUrl)
                         || !Uri.TryCreate(area.HttpManageUrl.Trim(), UriKind.Absolute, out var root)
                         || (root.Scheme != Uri.UriSchemeHttp && root.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        return area;
    }
}