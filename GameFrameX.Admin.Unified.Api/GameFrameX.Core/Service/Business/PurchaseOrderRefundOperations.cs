using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Core.Service.Business;

/// <summary>
/// 退款边界：退款是关联原单的独立事件流。未授予的意图被冻结交人工核对；已结算的订单只登记退款，不自动扣回权益。
/// </summary>
/// <remarks>
/// Refund boundary: a refund is an independent event stream linked to the original order. An ungranted intent is frozen for manual review;
/// a settled order only records the refund and never claws back entitlements automatically.
/// </remarks>
public class PurchaseOrderRefundOperations
{
    private readonly ISqlSugarClient _database;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 创建退款服务。
    /// </summary>
    /// <remarks>
    /// Creates the refund service.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="clock">时钟 / Clock</param>
    public PurchaseOrderRefundOperations(ISqlSugarClient database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    /// <summary>
    /// 登记退款发起：订单退款态从 none 推进到 requested，并冻结尚未结算的待发意图。重复登记幂等。
    /// </summary>
    /// <remarks>
    /// Records a refund request: advances the order refund state from none to requested and freezes unsettled delivery intents. Repeated calls are idempotent.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="publicOrderId">公开单号 / Public order identifier</param>
    /// <returns>本次是否首次登记 / Whether this call recorded it first</returns>
    public async Task<bool> RequestAsync(long applicationId, string publicOrderId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var order = await _database.Queryable<GameOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.PaymentState != null && row.OrderId == publicOrderId).FirstAsync();
        if (order == null || !PurchaseOrderPaymentState.IsPaid(order.PaymentState))
        {
            return false;
        }

        await _database.Ado.BeginTranAsync();
        try
        {
            var affected = await _database.Updateable<GameOrderEntity>()
                .SetColumns(row => new GameOrderEntity { RefundState = PurchaseOrderRefundState.Requested, Status = OrderStatusEnum.InitiateRefund, UpdateTime = now })
                .Where(row => row.Id == order.Id && row.RefundState == PurchaseOrderRefundState.None)
                .ExecuteCommandAsync();
            if (affected != 1)
            {
                await _database.Ado.CommitTranAsync();
                return false;
            }

            // 未结算的意图立即冻结：即使投递器此刻正持有租约，处理时也会先看到退款态而停止发放。
            await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { State = row.State == PurchaseOrderDeliveryState.Pending ? PurchaseOrderDeliveryState.Review : PurchaseOrderDeliveryState.AwaitingReceipt,
                    LastErrorCode = "refund-freeze", NextAttemptAt = now, LeaseOwner = null, LeaseUntil = 0 })
                .Where(row => row.PurchaseOrderId == order.Id && (row.State == PurchaseOrderDeliveryState.Pending || row.State == PurchaseOrderDeliveryState.InFlight || row.State == PurchaseOrderDeliveryState.AwaitingReceipt))
                .ExecuteCommandAsync();
            await _database.Ado.CommitTranAsync();
            return true;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 登记渠道已确认退款；重复登记幂等。已结算订单保留回执与账本，不自动扣回。
    /// </summary>
    /// <remarks>
    /// Records a channel-confirmed refund; repeated calls are idempotent. Settled orders keep their receipt and ledger and are not clawed back automatically.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="publicOrderId">公开单号 / Public order identifier</param>
    /// <returns>本次是否首次登记 / Whether this call recorded it first</returns>
    public async Task<bool> ConfirmAsync(long applicationId, string publicOrderId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var affected = await _database.Updateable<GameOrderEntity>()
            .SetColumns(row => new GameOrderEntity { RefundState = PurchaseOrderRefundState.Confirmed, Status = OrderStatusEnum.Refunded, UpdateTime = now })
            .Where(row => row.ApplicationId == applicationId && row.PaymentState != null && row.OrderId == publicOrderId && row.RefundState == PurchaseOrderRefundState.Requested)
            .ExecuteCommandAsync();
        return affected == 1;
    }
}
