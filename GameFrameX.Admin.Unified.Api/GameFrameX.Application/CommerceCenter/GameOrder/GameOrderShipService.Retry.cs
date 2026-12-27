using SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GameOrder;

public partial class GameOrderShipService
{
    private static readonly int[] RetrySeconds = { 5, 30, 120 };

    /// <summary>只登记订单已验付且游戏服明确未发放的采购。超时进入只读核对流程。</summary>
    private async Task RegisterRejectionAsync(long applicationId, string key, int previous)
    {
        var next = previous < RetrySeconds.Length
            ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + RetrySeconds[previous] : (long?)null;
        var count = previous + 1;
        var changed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { RejectionCount = count, NextRetryAt = next, ExplicitRetry = true })
            .Where(row => row.ApplicationId == applicationId && row.IdempotencyKey == key && row.Type == FulfillmentTypeEnum.Purchase &&
                (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.Failed)).ExecuteCommandAsync();
        if (changed != 1) { throw new InvalidOperationException("明确拒绝与采购账本不一致"); }
    }

    /// <summary>到期后在订单租约内复核状态。重复扫描、渠道回放及人工补发复用原采购键。</summary>
    public async Task RetryDueAsync(long now, CancellationToken cancellationToken)
    {
        // 已验付的订单本身就是持久化待办。只恢复尚无采购账本的首发，未知回执绝不走重投。
        var pending = await _db.Queryable<GameOrderEntity>()
            .Where(o => o.ProtocolVersion == 0 && o.Status == OrderStatusEnum.NotShipped && o.PaymentConfigVersionId > 0 &&
                // Xsolla 预创建时已有渠道单号，必须同时满足上方验付后的状态。Apple 单独保存签验结果。
                (((o.PayChannel == "wechat" || o.PayChannel == "alipay" || o.PayChannel == "google" || o.PayChannel == "xsolla") &&
                    o.ProviderTransactionId != null && o.ProviderTransactionId.Trim() != "") ||
                 (o.PayChannel == "apple" && o.AppleVerifiedTime > 0 && o.AppleTransactionId != null &&
                    o.AppleTransactionId.Trim() != "" &&
                    ((o.IsSandbox == true && o.AppleReceiptEnvironment == "Sandbox") ||
                     ((o.IsSandbox == null || o.IsSandbox == false) && o.AppleReceiptEnvironment == "Production")))) &&
                !SqlFunc.Subqueryable<GameOrderFulfillmentEntity>().Where(f => f.ApplicationId == o.ApplicationId &&
                    f.OrderId == o.Id && (f.Type == FulfillmentTypeEnum.Purchase || f.Type == FulfillmentTypeEnum.Refund)).Any())
            .OrderBy(o => o.Id).Take(25).ToListAsync();
        foreach (var order in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ShipAsync(order.Id, true, order.IsSandbox == true);
        }

        var orders = await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.Type == FulfillmentTypeEnum.Purchase && row.Status == FulfillmentStatusEnum.Failed &&
                row.DispatchProtocol == "keyed" && row.NextRetryAt <= now && row.RejectionCount >= 1 && row.RejectionCount <= 3)
            .OrderBy(row => row.NextRetryAt).Take(25).Select(row => row.OrderId).ToListAsync();
        foreach (var orderId in orders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var gate = OrderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                await using (var lease = await AcquireDatabaseLeaseAsync(orderId))
                {
                    var order = await GetOrderAsync(orderId);
                    if (order.Status == OrderStatusEnum.NotShipped && order.PaymentConfigVersionId is > 0)
                        { await DispatchPurchaseAsync(orderId, true, order.IsSandbox == true, true, scheduledAt: now); }
                }
            }
            finally { gate.Release(); }
        }
    }
}
