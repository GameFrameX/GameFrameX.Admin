using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;
using System.Security.Cryptography;
using System.Text;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 订单内容到道具快照的唯一读取口。所有订单的 Content 都必须是奖励快照（PlayerCreateOrderResponse），
/// 且必须与建单方写入的 <see cref="GameOrderEntity.GrantDigest"/>（服务端对同一份 Content 计算的 SHA-256）一致才算已验证：
/// 网页商城订单在 Buy 时把道具 Id 写成游戏侧 ConfigId 并计算摘要，直连订单由目录项携带同样的摘要；
/// 摘要为空或不一致说明道具标识语义未经验证（例如旧网页商城快照存的是商品主键），一律转人工，不猜映射、不改库。
/// </summary>
public static class FulfillmentItems
{
    /// <summary>读取道具快照；内容为空、不是奖励快照形态或摘要未验证时抛出原因码，由调用方转人工。</summary>
    public static List<PropertyItemResponse> Read(GameOrderEntity order)
    {
        if (string.IsNullOrWhiteSpace(order.Content))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容为空");
        }

        PlayerCreateOrderResponse snapshot;
        try
        {
            snapshot = JsonHelper.Deserialize<PlayerCreateOrderResponse>(order.Content)
                       ?? throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容解析失败");
        }
        catch (Exception exception) when (exception is not FulfillmentException)
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单内容不是奖励快照");
        }

        if (snapshot.RewardsItem == null || snapshot.RewardsItem.Count == 0 || snapshot.RewardsItem.Any(item => item == null || item.Count <= 0))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecInvalid, "订单奖励为空");
        }

        if (!IsVerified(order))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecUnverified, "订单内容摘要与建单方摘要不一致或缺失，道具标识语义未验证");
        }

        return snapshot.RewardsItem!;
    }

    /// <summary>
    /// 快照是否已验证：建单方摘要非空且等于服务端对当前 Content 计算的 SHA-256（十六进制，忽略大小写）。
    /// 旧网页商城订单没有摘要，Content 被改写过的订单摘要不一致，都视为未验证。
    /// </summary>
    public static bool IsVerified(GameOrderEntity order)
    {
        var expected = order.GrantDigest?.Trim();
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(order.Content))
        {
            return false;
        }

        return string.Equals(Sha256Hex(order.Content), expected, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>建单方摘要的计算口径：对将要原样写入 Content 的字符串按 UTF-8 取 SHA-256，小写十六进制。直连目录项与网页商城下单共用。</summary>
    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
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
            throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "角色或账号标识无效");
        }

        var role = await database.Queryable<GameRoleEntity>()
            .FirstAsync(row => row.Id == playerId && row.AreaId == order.AreaId && row.UserId == accountId && row.IsDeleted == false);
        if (role == null)
        {
            throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "角色不存在或不属于订单账号");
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
            throw new FulfillmentException(FulfillmentReasons.TargetInvalid, "区服不存在或未配置游戏服地址");
        }

        return area;
    }
}
