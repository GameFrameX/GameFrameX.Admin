using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 退款登记与本地入账。退款是关联原单的独立账本行：未发放的订单直接作废；
/// 已发放订单按订单来源处理——旧渠道订单经投递器按键扣回，直连订单只登记退款不扣回。
/// 两种口径的统一另行立项，本服务只保证两种情况都在账本留痕。
/// </summary>
public sealed class GamePlayerOrderRefundService : ITransientDependency
{
    /// <summary>直连订单已发放后退款只登记、不扣回时写入账本行的原因。</summary>
    public const string RecordedWithoutClawback = "refund-recorded-no-clawback";

    private readonly ISqlSugarClient _db;
    private readonly GamePlayerOrderFulfillmentIntentService _intents;
    private readonly GamePlayerOrderFulfillmentDispatcher _dispatcher;
    private readonly TimeProvider _clock;

    public GamePlayerOrderRefundService(ISqlSugarClient db, GamePlayerOrderFulfillmentIntentService intents, GamePlayerOrderFulfillmentDispatcher dispatcher, TimeProvider clock)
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
        var order = await ReadOrderAsync(orderId);
        await RequestAsync(order, reason, operatorId);
        return await ConfirmAsync(orderId, cancellationToken);
    }

    /// <summary>
    /// 只登记退款发起：登记退款意图并冻结未落定的采购意图。直连订单同时推进为发起退款，等待渠道确认；
    /// 旧渠道订单保持原状态，由调用方在渠道退款成功后再确认本地入账。订单行以快照版本认领，与结算及退款确认互斥。
    /// </summary>
    public async Task<GamePlayerOrderFulfillmentEntity> RequestAsync(GamePlayerOrderEntity order, string reason, long operatorId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        // 版本冲突时回滚后重试，由重新读取到的订单状态决定结果。
        return await SqlSugarTransactionRunner.ExecuteMainAsync(_db, async () =>
        {
            var current = await ReadOrderAsync(order.Id);
            await RowVersionGuard.ConfirmUnchangedAsync(_db, current);
            var refund = await _intents.EnsureRefundIntentAsync(current, reason, operatorId);
            await _intents.FreezeForRefundAsync(current.ApplicationId, current.Id, now);
            // 只登记发起：退款行在渠道确认前不进入投递循环，确认时再按是否需要扣回决定是否调度。
            await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                .SetColumns(row => new GamePlayerOrderFulfillmentEntity { NextRetryAt = null })
                .Where(row => row.Id == refund.Id && row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending)
                .ExecuteCommandAsync();
            if (current.IsDirectPurchase && current.Status is GamePlayerOrderStatusEnum.NotShipped or GamePlayerOrderStatusEnum.Shipped)
            {
                await _db.Updateable<GamePlayerOrderEntity>()
                    .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.InitiateRefund)
                    .Where(row => row.Id == current.Id && (row.Status == GamePlayerOrderStatusEnum.NotShipped || row.Status == GamePlayerOrderStatusEnum.Shipped))
                    .ExecuteCommandAsync();
            }

            return refund;
        }, OptimisticRetry.IsVersionConflict);
    }

    /// <summary>
    /// 退款确认后的本地入账。权益尚未发放（含直连订单只登记了退款发起）时作废订单与两条账本行，采购意图在途则先等核对结果；
    /// 旧渠道已发放订单交给投递器按键扣回；直连已发放订单只登记不扣回。订单行与退款行以快照版本认领后再分支，与结算及采购入账互斥。
    /// </summary>
    public async Task<FulfillmentResult> ConfirmAsync(long orderId, CancellationToken cancellationToken = default)
    {
        // 版本冲突时回滚后重试，由重新读取到的订单与退款状态决定分支。
        var outcome = await OptimisticRetry.ExecuteAsync<RefundConfirmation>(async () =>
        {
            await _db.Ado.BeginTranAsync();
            try
            {
                var now = _clock.GetUtcNow().ToUnixTimeSeconds();
                var order = await ReadOrderAsync(orderId);
                var refund = await ReadRefundAsync(order.ApplicationId, order.Id);
                if (refund == null)
                {
                    throw new InvalidOperationException("退款意图不存在，请先登记退款");
                }

                await RowVersionGuard.ConfirmUnchangedAsync(_db, order);
                await RowVersionGuard.ConfirmUnchangedAsync(_db, refund);

                var granted = await _db.Queryable<GamePlayerOrderFulfillmentEntity>().AnyAsync(row =>
                    row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase
                    && row.Status == GamePlayerOrderFulfillmentStatusEnum.Success);
                var undelivered = order.Status is GamePlayerOrderStatusEnum.Unpaid or GamePlayerOrderStatusEnum.NotShipped
                                  || (order.Status is GamePlayerOrderStatusEnum.InitiateRefund or GamePlayerOrderStatusEnum.RefundAgreement && !granted);
                if (undelivered)
                {
                    if (await _db.Queryable<GamePlayerOrderFulfillmentEntity>().AnyAsync(row =>
                            row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase
                            && (row.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight || row.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt)))
                    {
                        await _db.Ado.CommitTranAsync();
                        return new RefundConfirmation(new FulfillmentResult(FulfillmentOutcome.Busy, "采购发放待核对，暂不能作废"), 0);
                    }

                    await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                        .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                        .Where(row => row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase
                                      && (row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending || row.Status == GamePlayerOrderFulfillmentStatusEnum.Review))
                        .ExecuteCommandAsync();
                    await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                        .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                        .Where(row => row.Id == refund.Id && row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending)
                        .ExecuteCommandAsync();
                    await _db.Updateable<GamePlayerOrderEntity>()
                        .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Voided)
                        .Where(row => row.Id == order.Id && (row.Status == GamePlayerOrderStatusEnum.Unpaid || row.Status == GamePlayerOrderStatusEnum.NotShipped
                                                                                                            || row.Status == GamePlayerOrderStatusEnum.InitiateRefund || row.Status == GamePlayerOrderStatusEnum.RefundAgreement))
                        .ExecuteCommandAsync();
                    await _db.Ado.CommitTranAsync();
                    return new RefundConfirmation(new FulfillmentResult(FulfillmentOutcome.Voided, "订单未发放，已作废"), 0);
                }

                if (order.Status is GamePlayerOrderStatusEnum.Refunded or GamePlayerOrderStatusEnum.Voided)
                {
                    await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                        .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Voided, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
                        .Where(row => row.Id == refund.Id && row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending)
                        .ExecuteCommandAsync();
                    await _db.Ado.CommitTranAsync();
                    return new RefundConfirmation(new FulfillmentResult(FulfillmentOutcome.Settled, "退款已入账"), 0);
                }

                if (order.IsDirectPurchase)
                {
                    await _db.Updateable<GamePlayerOrderEntity>()
                        .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Refunded)
                        .Where(row => row.Id == order.Id && (row.Status == GamePlayerOrderStatusEnum.InitiateRefund || row.Status == GamePlayerOrderStatusEnum.Shipped
                                                                                                                    || row.Status == GamePlayerOrderStatusEnum.RefundAgreement))
                        .ExecuteCommandAsync();
                    await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                        .SetColumns(row => new GamePlayerOrderFulfillmentEntity
                        {
                            Status = GamePlayerOrderFulfillmentStatusEnum.Voided,
                            FailureReason = RecordedWithoutClawback,
                            NextRetryAt = null,
                            LeaseOwner = null,
                            LeaseUntil = 0
                        })
                        .Where(row => row.Id == refund.Id && row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending)
                        .ExecuteCommandAsync();
                    await _db.Ado.CommitTranAsync();
                    // 已发放的直连订单只登记退款（不扣回）；从未发放的订单没有任何权益变动，按作废回报。
                    var delivered = await _db.Queryable<GamePlayerOrderFulfillmentEntity>().AnyAsync(row => row.ApplicationId == order.ApplicationId
                                                                                                            && row.OrderId == order.Id && row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase && row.Status == GamePlayerOrderFulfillmentStatusEnum.Success);
                    return new RefundConfirmation(
                        delivered ? new FulfillmentResult(FulfillmentOutcome.Settled, "退款已登记") : new FulfillmentResult(FulfillmentOutcome.Voided, "订单未发放，退款已登记"),
                        0);
                }

                if (order.Status is not (GamePlayerOrderStatusEnum.Shipped or GamePlayerOrderStatusEnum.Completed))
                {
                    await _db.Ado.CommitTranAsync();
                    return new RefundConfirmation(new FulfillmentResult(FulfillmentOutcome.Busy, "订单退款状态待核对"), 0);
                }

                await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                    .SetColumns(row => new GamePlayerOrderFulfillmentEntity { NextRetryAt = now, LeaseOwner = null, LeaseUntil = 0 })
                    .Where(row => row.Id == refund.Id)
                    .ExecuteCommandAsync();
                await _db.Ado.CommitTranAsync();
                return new RefundConfirmation(null, refund.Id);
            }
            catch
            {
                await _db.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);

        if (outcome.Result != null)
        {
            return outcome.Result;
        }

        return await _dispatcher.DispatchAsync(outcome.RefundId, GamePlayerOrderFulfillmentDispatcher.InlineWorker, cancellationToken);
    }

    /// <summary>退款确认事务的结果：已有定论时携带结果，需要按键扣回时只携带待投递的退款行主键。</summary>
    private sealed record RefundConfirmation(FulfillmentResult? Result, long RefundId);

    private async Task<GamePlayerOrderEntity> ReadOrderAsync(long orderId)
    {
        return await _db.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == orderId).FirstAsync()
               ?? throw new FulfillmentException("order-missing", "订单不存在");
    }

    private async Task<GamePlayerOrderFulfillmentEntity?> ReadRefundAsync(long applicationId, long orderId)
    {
        return await _db.Queryable<GamePlayerOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == GamePlayerOrderFulfillmentTypeEnum.Refund)
            .OrderBy(row => row.Id, OrderByType.Desc).FirstAsync();
    }
}