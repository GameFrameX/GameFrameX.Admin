using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 退款登记与本地入账。退款是关联原单的独立账本行：未发放的订单直接作废；
/// 已发放订单按订单来源处理——旧渠道订单经投递器按键扣回，直连订单只登记退款不扣回。
/// 两种口径的统一另行立项，本服务只保证两种情况都在账本留痕。
/// </summary>
public sealed class FulfillmentRefundService
{
    /// <summary>直连订单已发放后退款只登记、不扣回时写入账本行的原因。</summary>
    public const string RecordedWithoutClawback = "refund-recorded-no-clawback";

    private readonly ISqlSugarClient _db;
    private readonly FulfillmentIntentService _intents;
    private readonly FulfillmentDispatcher _dispatcher;
    private readonly TimeProvider _clock;

    public FulfillmentRefundService(ISqlSugarClient db, FulfillmentIntentService intents, FulfillmentDispatcher dispatcher, TimeProvider clock)
    {
        _db = db;
        _intents = intents;
        _dispatcher = dispatcher;
        _clock = clock;
    }

    /// <summary>
    /// 渠道已退款（渠道退款通知，或后台渠道退款已成功）：登记退款意图并立即本地入账——
    /// 未发放作废，旧渠道已发放扣回，直连已发放只登记。
    /// </summary>
    public async Task<FulfillmentResult> RecordChannelRefundAsync(long orderId, string reason, long operatorId = 0, CancellationToken cancellationToken = default)
    {
        var order = await LoadOrderAsync(orderId);
        await RequestAsync(order, reason, operatorId);
        return await ConfirmAsync(orderId, cancellationToken);
    }

    /// <summary>
    /// 只登记退款发起：登记退款意图并冻结未落定的采购意图。直连订单同时推进为发起退款，等待渠道确认；
    /// 旧渠道订单保持原状态，由调用方在渠道退款成功后再确认本地入账。
    /// </summary>
    public async Task<GameOrderFulfillmentEntity> RequestAsync(GameOrderEntity order, string reason, long operatorId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        await _db.Ado.BeginTranAsync();
        try
        {
            var current = await LockOrderAsync(order.Id);
            var refund = await _intents.EnsureRefundIntentAsync(current, reason, operatorId);
            await _intents.FreezeForRefundAsync(current.ApplicationId, current.Id, now);
            if (current.IsDirectPurchase && current.Status is OrderStatusEnum.NotShipped or OrderStatusEnum.Shipped)
            {
                await _db.Updateable<GameOrderEntity>()
                    .SetColumns(row => row.Status == OrderStatusEnum.InitiateRefund)
                    .Where(row => row.Id == current.Id && (row.Status == OrderStatusEnum.NotShipped || row.Status == OrderStatusEnum.Shipped))
                    .ExecuteCommandAsync();
            }

            await _db.Ado.CommitTranAsync();
            return refund;
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 退款确认后的本地入账。订单未付款或未发货时作废（若有采购意图在途则先等核对结果）；
    /// 旧渠道已发放订单交给投递器按键扣回；直连已发放订单只登记不扣回。
    /// </summary>
    public async Task<FulfillmentResult> ConfirmAsync(long orderId, CancellationToken cancellationToken = default)
    {
        long refundId;
        await _db.Ado.BeginTranAsync();
        try
        {
            var now = _clock.GetUtcNow().ToUnixTimeSeconds();
            var order = await LockOrderAsync(orderId);
            var refund = await LockRefundAsync(order.ApplicationId, order.Id);
            if (refund == null)
            {
                throw new InvalidOperationException("退款意图不存在，请先登记退款");
            }

            if (order.Status is OrderStatusEnum.Unpaid or OrderStatusEnum.NotShipped)
            {
                if (await _db.Queryable<GameOrderFulfillmentEntity>().AnyAsync(row =>
                        row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Purchase
                        && (row.Status == FulfillmentStatusEnum.InFlight || row.Status == FulfillmentStatusEnum.AwaitingReceipt)))
                {
                    await _db.Ado.CommitTranAsync();
                    return new FulfillmentResult(FulfillmentOutcome.Busy, "采购发放待核对，暂不能作废");
                }

                await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                    .Where(row => row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Purchase
                                  && (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.Review))
                    .ExecuteCommandAsync();
                await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                    .Where(row => row.Id == refund.Id && row.Status == FulfillmentStatusEnum.Pending)
                    .ExecuteCommandAsync();
                await _db.Updateable<GameOrderEntity>()
                    .SetColumns(row => row.Status == OrderStatusEnum.Voided)
                    .Where(row => row.Id == order.Id && (row.Status == OrderStatusEnum.Unpaid || row.Status == OrderStatusEnum.NotShipped))
                    .ExecuteCommandAsync();
                await _db.Ado.CommitTranAsync();
                return new FulfillmentResult(FulfillmentOutcome.Voided, "订单未发放，已作废");
            }

            if (order.Status is OrderStatusEnum.Refunded or OrderStatusEnum.Voided)
            {
                await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                    .Where(row => row.Id == refund.Id && row.Status == FulfillmentStatusEnum.Pending)
                    .ExecuteCommandAsync();
                await _db.Ado.CommitTranAsync();
                return new FulfillmentResult(FulfillmentOutcome.Settled, "退款已入账");
            }

            if (order.IsDirectPurchase)
            {
                await _db.Updateable<GameOrderEntity>()
                    .SetColumns(row => row.Status == OrderStatusEnum.Refunded)
                    .Where(row => row.Id == order.Id && (row.Status == OrderStatusEnum.InitiateRefund || row.Status == OrderStatusEnum.Shipped
                                                         || row.Status == OrderStatusEnum.RefundAgreement))
                    .ExecuteCommandAsync();
                await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity
                    {
                        Status = FulfillmentStatusEnum.Voided,
                        FailureReason = RecordedWithoutClawback,
                        NextRetryAt = null,
                        LeaseOwner = null,
                        LeaseUntil = 0,
                    })
                    .Where(row => row.Id == refund.Id && row.Status == FulfillmentStatusEnum.Pending)
                    .ExecuteCommandAsync();
                await _db.Ado.CommitTranAsync();
                return new FulfillmentResult(FulfillmentOutcome.Settled, "退款已登记");
            }

            if (order.Status is not (OrderStatusEnum.Shipped or OrderStatusEnum.Completed))
            {
                await _db.Ado.CommitTranAsync();
                return new FulfillmentResult(FulfillmentOutcome.Busy, "订单退款状态待核对");
            }

            await _db.Updateable<GameOrderFulfillmentEntity>()
                .SetColumns(row => new GameOrderFulfillmentEntity { NextRetryAt = now, LeaseOwner = null, LeaseUntil = 0 })
                .Where(row => row.Id == refund.Id)
                .ExecuteCommandAsync();
            refundId = refund.Id;
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        return await _dispatcher.DispatchAsync(refundId, FulfillmentDispatcher.InlineWorker, cancellationToken);
    }

    private async Task<GameOrderEntity> LoadOrderAsync(long orderId)
    {
        return await _db.Queryable<GameOrderEntity>().Where(row => row.Id == orderId).FirstAsync()
               ?? throw new FulfillmentException("order-missing", "订单不存在");
    }

    private async Task<GameOrderEntity> LockOrderAsync(long orderId)
    {
        var query = _db.Queryable<GameOrderEntity>().Where(row => row.Id == orderId);
        if (_db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            query = query.TranLock(DbLockType.Wait);
        }

        return await query.FirstAsync() ?? throw new FulfillmentException("order-missing", "订单不存在");
    }

    private async Task<GameOrderFulfillmentEntity?> LockRefundAsync(long applicationId, long orderId)
    {
        var query = _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Refund);
        if (_db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            query = query.TranLock(DbLockType.Wait);
        }

        return await query.OrderBy(row => row.Id, OrderByType.Desc).FirstAsync();
    }
}
