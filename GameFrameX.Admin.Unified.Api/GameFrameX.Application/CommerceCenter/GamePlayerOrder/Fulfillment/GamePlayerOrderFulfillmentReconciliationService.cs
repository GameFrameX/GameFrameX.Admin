using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>发货对账：已付订单缺少账本行时按原键补建意图，并统计超龄未落定的账本行供值班告警。</summary>
public sealed class GamePlayerOrderFulfillmentReconciliationService : ITransientDependency
{
    private readonly ISqlSugarClient _db;
    private readonly GamePlayerOrderFulfillmentIntentService _intents;
    private readonly TimeProvider _clock;

    public GamePlayerOrderFulfillmentReconciliationService(ISqlSugarClient db, GamePlayerOrderFulfillmentIntentService intents, TimeProvider clock)
    {
        _db = db;
        _intents = intents;
        _clock = clock;
    }

    /// <summary>
    /// 已付订单本身就是持久化待办：未发货却没有任何采购账本行的订单在这里补建意图，返回修复条数。
    /// 缺少公开单号或奖励快照的订单无法建意图，留在订单侧待人工。
    /// </summary>
    public async Task<int> RepairMissingIntentsAsync(int limit = 200)
    {
        var paidOrders = await _db.Queryable<GamePlayerOrderEntity>()
            .Where(order => order.Status == GamePlayerOrderStatusEnum.NotShipped && order.OrderId != null && order.OrderId != ""
                            && !SqlFunc.Subqueryable<GamePlayerOrderFulfillmentEntity>().Where(ledger => ledger.ApplicationId == order.ApplicationId
                                                                                                         && ledger.OrderId == order.Id && ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase).Any())
            .OrderBy(order => order.Id)
            .Take(limit)
            .ToListAsync();
        var repaired = 0;
        foreach (var order in paidOrders)
        {
            try
            {
                await _intents.EnsurePurchaseIntentAsync(order);
                repaired++;
            }
            catch (FulfillmentException)
            {
                // 无法建意图的订单不重试：它会在账本页之外由订单侧的未发货状态暴露给运营。
            }
        }

        return repaired;
    }

    /// <summary>首次投递后超过指定秒数仍未落定的账本行数。</summary>
    public async Task<int> CountOverdueAsync(long olderThanSeconds)
    {
        var threshold = _clock.GetUtcNow().ToUnixTimeSeconds() - olderThanSeconds;
        return await _db.Queryable<GamePlayerOrderFulfillmentEntity>()
            .Where(ledger => (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Pending || ledger.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight
                                                                                            || ledger.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt)
                             && ledger.FirstAttemptAt != 0 && ledger.FirstAttemptAt <= threshold)
            .CountAsync();
    }
}