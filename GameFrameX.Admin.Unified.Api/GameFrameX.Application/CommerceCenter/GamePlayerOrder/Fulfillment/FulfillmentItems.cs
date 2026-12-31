using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;
using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 订单内容到道具快照的唯一读取口。所有订单的 Content 都必须是奖励快照（GamePlayerOrderRewardSnapshot），且必须带规范来源证明才算已验证：
/// <see cref="GamePlayerOrderEntity.GrantDigest"/> 是唯一建单入口（<c>GamePlayerOrderCreationService.InsertOrderRowAsync</c>）写入的
/// <c>v2:&lt;sha256(Content)&gt;</c>——摘要前缀标记「由建单入口对规范快照计算、道具 Id 已由服务端解析为游戏侧 ConfigId」，
/// 只有前缀正确且摘要与当前 Content 一致才放行。裸十六进制摘要（并入前的目录订单与测试种子）、空摘要、Content 被改写的订单，
/// 无论摘要是否一致都视为未验证，一律转人工，不猜映射、不改库。
/// </summary>
public static class FulfillmentItems
{
    /// <summary>规范快照摘要的版本前缀：只有建单入口会写出带此前缀的摘要。</summary>
    public const string CanonicalDigestPrefix = "v2:";

    /// <summary>类型化发放的 <see cref="GamePlayerOrderRewardSnapshot.GrantKind"/> 取值：道具由游戏服按 GrantSpec 规格在目录中定位，快照允许没有 RewardsItem。</summary>
    public const string TypedGrantKind = "typed";

    /// <summary>
    /// 读取道具快照；内容为空、不是奖励快照形态或摘要未验证时抛出原因码，由调用方转人工。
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

        if (!IsVerified(order))
        {
            throw new FulfillmentException(FulfillmentReasons.GrantSpecUnverified, "订单快照缺少规范来源证明或摘要不一致，道具标识语义未验证");
        }

        return noRewards ? new List<PropertyItemResponse>() : snapshot.RewardsItem!;
    }

    /// <summary>快照是否为类型化发放。</summary>
    public static bool IsTyped(GamePlayerOrderRewardSnapshot snapshot)
    {
        return string.Equals(snapshot.GrantKind?.Trim(), TypedGrantKind, StringComparison.Ordinal);
    }

    /// <summary>
    /// 快照是否已验证：建单方摘要带 <see cref="CanonicalDigestPrefix"/> 且其后的小写十六进制等于服务端对当前 Content 计算的 SHA-256。
    /// 裸摘要、空摘要、前缀不符、Content 被改写都视为未验证。
    /// </summary>
    public static bool IsVerified(GamePlayerOrderEntity order)
    {
        var expected = order.GrantDigest?.Trim();
        if (string.IsNullOrWhiteSpace(expected) || !expected.StartsWith(CanonicalDigestPrefix, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(order.Content))
        {
            return false;
        }

        var hex = expected[CanonicalDigestPrefix.Length..];
        return hex.Length == 64 && hex.All(Uri.IsHexDigit) && string.Equals(Sha256Hex(order.Content), hex, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>规范快照摘要：建单入口对将要原样写入 Content 的规范快照计算，写作 <c>v2:</c> + SHA-256（小写十六进制）。</summary>
    public static string CanonicalDigest(string content)
    {
        return CanonicalDigestPrefix + Sha256Hex(content);
    }

    /// <summary>摘要的计算口径：对文本按 UTF-8 取 SHA-256，小写十六进制。</summary>
    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>意图的道具摘要：对账本行道具明细的规范 JSON 取 SHA-256，随发放 / 核对请求发往游戏服并由回执回显；只有回显一致的回执才算与意图匹配。</summary>
    public static string DigestOf(List<PropertyItemResponse> items)
    {
        return Sha256Hex(ToJson(items));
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
