using Microsoft.Extensions.Options;
using GameFrameX.Core.Extension;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>玩家订单查询和在途分页统一使用经校验的玩家范围。</summary>
public sealed class GamePlayerOrderQueryService : ITransientDependency
{
    private readonly TimeProvider _clock;
    private readonly ISqlSugarClient database;
    private readonly GamePlayerOrderCursorCodec _cursorCodec;

    public GamePlayerOrderQueryService(ISqlSugarClient database, IOptions<GamePlayerOrderOptions> options, TimeProvider clock)
    {
        this.database = database;
        _clock = clock;
        _cursorCodec = new GamePlayerOrderCursorCodec(options.Value, clock);
    }


    /// <summary>
    /// 按公开单号查找本人当前作用域内的订单；作用域任何一项不符都视为不可见。
    /// </summary>
    /// <remarks>
    /// Finds an order by public identifier within the caller's current scope; any scope mismatch counts as invisible.
    /// </remarks>
    /// <param name="scope">订单作用域 / Order scope</param>
    /// <param name="publicOrderId">公开单号 / Public order identifier</param>
    /// <returns>可见订单；不存在或不可见返回 null / Visible order, or null when absent or invisible</returns>
    public async Task<GamePlayerOrderEntity?> FindVisibleAsync(GamePlayerOrderScope scope, string publicOrderId)
    {
        if (string.IsNullOrEmpty(publicOrderId) || publicOrderId.Length > 64)
        {
            return null;
        }

        return await ScopeQuery(database, scope)
            .Where(order => order.OrderId == publicOrderId)
            .FirstAsync();
    }

    /// <summary>
    /// 按键集分页恢复在途订单。游标携带上一页末条订单的创建时间与主键并签名，后续页只取排在其后的订单；
    /// 翻页期间新增的订单出现在前页，离开在途的订单不再占位，服务端不保存任何快照。
    /// </summary>
    /// <remarks>
    /// Pages in-flight orders by keyset. The signed cursor carries the creation time and primary key of the last order of the previous page;
    /// later pages only return orders sorted after it. Orders created during paging appear on earlier pages and orders that leave
    /// the in-flight set no longer hold a slot; the server keeps no snapshot.
    /// </remarks>
    /// <param name="scope">订单作用域 / Order scope</param>
    /// <param name="cursor">上一页游标；首页为空 / Cursor from the previous page, or null for the first page</param>
    /// <param name="limit">页长 / Page size</param>
    /// <returns>一页在途订单 / One page of in-flight orders</returns>
    /// <exception cref="GamePlayerOrderException">游标无效或过期时抛出 / Thrown when the cursor is invalid or expired</exception>
    public async Task<GamePlayerOrderPage> ListPendingAsync(GamePlayerOrderScope scope, string? cursor, int limit)
    {
        long? createdBefore = null;
        long? idAfter = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            ClientRequestTrace.Current?.Step("验证待处理订单游标");
            if (!_cursorCodec.TryDecode(cursor, out var cursorCreatedTime, out var cursorOrderId))
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidCursor);
            }

            createdBefore = cursorCreatedTime;
            idAfter = cursorOrderId;
        }

        // 在途订单：待支付、已付待发、退款处理中；已作废、已发货、已退款为终态，不再返回。
        var query = ScopeQuery(database, scope)
            .Where(order => order.Status == GamePlayerOrderStatusEnum.Unpaid || order.Status == GamePlayerOrderStatusEnum.NotShipped
                                                                             || order.Status == GamePlayerOrderStatusEnum.InitiateRefund);
        if (createdBefore is long since && idAfter is long after)
        {
            query = query.Where(order => order.CreatedTime < since || (order.CreatedTime == since && order.Id < after));
        }

        // 多取一条判断是否还有下一页；排序键与游标一致，保证翻页不重不漏。
        ClientRequestTrace.Current?.Step("读取待处理订单列表");
        var (rows, nextCursor) = await query.OrderBy(order => order.CreatedTime, OrderByType.Desc).OrderBy(order => order.Id, OrderByType.Desc)
            .ToCursorPageAsync(limit, (last, _) => _cursorCodec.Encode(last.CreatedTime, last.Id));
        return new GamePlayerOrderPage
        {
            AsOf = _clock.GetUtcNow().ToUnixTimeSeconds(),
            Orders = rows,
            NextCursor = nextCursor
        };
    }

    internal static ISugarQueryable<GamePlayerOrderEntity> ScopeQuery(ISqlSugarClient database, GamePlayerOrderScope scope)
    {
        var query = database.Queryable<GamePlayerOrderEntity>()
            .Where(order => order.IsDirectPurchase && order.ApplicationId == scope.ApplicationId
                                                   && order.SourcePackageId == scope.SourcePackageId
                                                   && order.AccountId == scope.AccountId
                                                   && order.PlayerId == scope.PlayerId
                                                   && order.AreaId == scope.AreaId);
        return scope.WeChatPayerDigest == null
            ? query
            : query.Where(order => order.PayChannel == "wechatminigame" &&
                                   order.Environment == scope.Environment && order.ChannelPayerDigest == scope.WeChatPayerDigest);
    }
}