using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GameOrder.Services;

/// <summary>
/// 履约对账：补建缺失的待发意图、汇总超龄意图、对回执未知的意图主动向游戏服核对。所有修复都复用原意图键，不产生新键。
/// </summary>
/// <remarks>
/// Fulfillment reconciliation: recreates missing delivery intents, reports overdue intents and verifies unknown receipts with the game server.
/// Every repair reuses the original intent key and never creates a new one.
/// </remarks>
public sealed class PurchaseOrderReconciliationService
{
    private readonly ISqlSugarClient _database;
    private readonly PurchaseOrderPaymentService _paymentService;
    private readonly PurchaseOrderFulfillmentDispatcher _dispatcher;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 创建对账服务。
    /// </summary>
    /// <remarks>
    /// Creates the reconciliation service.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="paymentService">支付确认服务 / Payment confirmation service</param>
    /// <param name="dispatcher">履约投递器 / Fulfillment dispatcher</param>
    /// <param name="clock">时钟 / Clock</param>
    public PurchaseOrderReconciliationService(ISqlSugarClient database, PurchaseOrderPaymentService paymentService,
        PurchaseOrderFulfillmentDispatcher dispatcher, TimeProvider clock)
    {
        _database = database;
        _paymentService = paymentService;
        _dispatcher = dispatcher;
        _clock = clock;
    }

    /// <summary>
    /// 为已付但缺少待发意图的订单补建意图，返回修复条数。
    /// </summary>
    /// <remarks>
    /// Recreates delivery intents for paid orders that lack one and returns how many were repaired.
    /// </remarks>
    /// <param name="limit">单次最多处理条数 / Maximum orders per call</param>
    /// <returns>修复条数 / Number of repaired orders</returns>
    public async Task<int> RepairMissingIntentsAsync(int limit = 200)
    {
        var paidOrders = await _database.Queryable<GameOrderEntity>()
            .Where(order => order.ProtocolVersion > 0 && order.Status >= OrderStatusEnum.NotShipped && order.Status != OrderStatusEnum.Voided
                            && order.FulfillmentKey != null
                            && !SqlFunc.Subqueryable<GamePurchaseOrderFulfillmentEntity>().Where(intent => intent.ApplicationId == order.ApplicationId
                                && intent.FulfillmentKey == order.FulfillmentKey).Any())
            .OrderBy(order => order.Id)
            .Take(limit)
            .ToListAsync();
        var repaired = 0;
        foreach (var order in paidOrders)
        {
            var hasIntent = await _database.Queryable<GamePurchaseOrderFulfillmentEntity>()
                .AnyAsync(intent => intent.ApplicationId == order.ApplicationId && intent.FulfillmentKey == order.FulfillmentKey);
            if (hasIntent)
            {
                continue;
            }

            await _paymentService.EnsureIntentAsync(order);
            repaired++;
        }

        return repaired;
    }

    /// <summary>
    /// 列出超过指定秒数仍未结算的意图（含待发、回执未知、人工核对），供值班与差异报告使用。
    /// </summary>
    /// <remarks>
    /// Lists intents that are still unsettled after the given number of seconds (pending, unknown receipt or under review) for on-call and diff reports.
    /// </remarks>
    /// <param name="olderThanSeconds">超龄秒数 / Age threshold in seconds</param>
    /// <returns>超龄意图 / Overdue intents</returns>
    public async Task<IReadOnlyList<GamePurchaseOrderFulfillmentEntity>> FindOverdueAsync(long olderThanSeconds)
    {
        var threshold = _clock.GetUtcNow().ToUnixTimeSeconds() - olderThanSeconds;
        return await _database.Queryable<GamePurchaseOrderFulfillmentEntity>()
            .Where(intent => intent.State != PurchaseOrderDeliveryState.Settled
                             && intent.FirstAttemptAt != 0 && intent.FirstAttemptAt <= threshold)
            .OrderBy(intent => intent.FirstAttemptAt)
            .Take(500)
            .ToListAsync();
    }

    /// <summary>
    /// 立即对所有回执未知的意图执行一轮核对（不等退避时间），返回处理条数。
    /// </summary>
    /// <remarks>
    /// Runs one verification round over all intents with unknown receipts immediately, ignoring back-off, and returns how many were handled.
    /// </remarks>
    /// <param name="workerId">持有者标识 / Holder identifier</param>
    /// <returns>处理条数 / Number of intents handled</returns>
    public async Task<int> ReconcileUnknownReceiptsAsync(string workerId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
            .SetColumns(intent => new GamePurchaseOrderFulfillmentEntity { NextAttemptAt = now })
            .Where(intent => intent.State == PurchaseOrderDeliveryState.AwaitingReceipt && intent.LeaseUntil <= now)
            .ExecuteCommandAsync();
        return await _dispatcher.DispatchDueAsync(workerId);
    }
}
