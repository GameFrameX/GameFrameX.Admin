using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 唯一的发货投递器。按租约领取账本行，向订单所属区服的游戏服发放、核对或扣除，并按回执推进状态。
/// 回调内联调用与后台循环调用走同一条路径；同一账本行同一时刻只有一个租约持有者。
/// 只有字段全等的终局回执才允许在同一事务内落定账本、订单与角色累充。
/// </summary>
public sealed class FulfillmentDispatcher
{
    /// <summary>回调内联投递使用的持有者标识。</summary>
    public const string InlineWorker = "inline";

    private readonly ISqlSugarClient _db;
    private readonly FulfillmentClient _client;
    private readonly FulfillmentOptions _options;
    private readonly TimeProvider _clock;
    private readonly FulfillmentIntentService _intents;

    public FulfillmentDispatcher(ISqlSugarClient db, FulfillmentClient client, FulfillmentOptions options, TimeProvider clock, FulfillmentIntentService intents)
    {
        _db = db;
        _client = client;
        _options = options;
        _clock = clock;
        _intents = intents;
    }

    /// <summary>
    /// 后台循环入口：领取到期的账本行逐条推进，返回实际处理条数。
    /// 到期条件：发放意图或待核对且重试时刻已到，或投递中且租约已过期（只核对不重投），且租约空闲或已过期。
    /// 发放意图行的重试时刻为空表示等待外部确认（例如只登记发起的退款），不参与后台领取。
    /// </summary>
    public async Task<int> DispatchDueAsync(string workerId, int limit = 50, CancellationToken cancellationToken = default)
    {
        var now = Now();
        var due = await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.AwaitingReceipt
                           || row.Status == FulfillmentStatusEnum.InFlight)
                          && (((row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.AwaitingReceipt) && row.NextRetryAt <= now)
                              || (row.Status == FulfillmentStatusEnum.InFlight && (row.NextRetryAt == null || row.NextRetryAt <= now)))
                          && row.LeaseUntil <= now)
            .OrderBy(row => row.NextRetryAt)
            .Take(limit)
            .Select(row => row.Id)
            .ToListAsync();
        var handled = 0;
        foreach (var ledgerId in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await TryLeaseAsync(ledgerId, workerId, now))
            {
                continue;
            }

            try
            {
                await ProcessAsync(ledgerId, workerId, cancellationToken);
                handled++;
                await ReleaseLeaseAsync(ledgerId, workerId);
            }
            catch
            {
                // 处理中抛出的异常原样上抛，租约不释放：到期后由后台循环接管，避免同一账本行被立即重复投递。
                throw;
            }
        }

        return handled;
    }

    /// <summary>
    /// 回调、验票、到期认领与人工发货的内联入口：先确保采购意图存在，再立即投递一次。
    /// 未到期或被其他持有者占用时返回相应结果，由后台循环接续；无法建意图的订单直接返回待人工。
    /// </summary>
    public async Task<FulfillmentResult> DeliverAsync(long orderId, long operatorId = 0, CancellationToken cancellationToken = default)
    {
        GameOrderFulfillmentEntity ledger;
        try
        {
            var order = await LoadOrderAsync(orderId);
            if (!order.Status.IsPaid())
            {
                return new FulfillmentResult(FulfillmentOutcome.Review, "订单未支付");
            }

            ledger = await _intents.EnsurePurchaseIntentAsync(order, operatorId);
        }
        catch (FulfillmentException exception)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, exception.Message);
        }

        return await DispatchAsync(ledger.Id, InlineWorker, cancellationToken);
    }

    /// <summary>
    /// 立即推进一条账本行。终态直接返回；投递中且租约有效、或尚未到重试时刻时不推进。
    /// 领取租约后处理并在结束时释放；处理中抛出的异常原样上抛，租约到期后由后台循环接管。
    /// 另一持有者正在投递时短暂轮询等待其结果（不使用数据库锁）：并发重复回调由此收敛到同一结果；等待超时按忙返回。
    /// </summary>
    public async Task<FulfillmentResult> DispatchAsync(long ledgerId, string workerId, CancellationToken cancellationToken = default)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var result = await DispatchOnceAsync(ledgerId, workerId, cancellationToken);
            if (result.Outcome != FulfillmentOutcome.Busy || started.Elapsed >= ConcurrentDispatchWait) { return result; }
            await Task.Delay(50, cancellationToken);
        }
    }

    /// <summary>并发重复投递等待另一持有者出结果的最长时间；超时后按忙返回，由调用方或后台循环接续。</summary>
    private static readonly TimeSpan ConcurrentDispatchWait = TimeSpan.FromSeconds(2);

    private async Task<FulfillmentResult> DispatchOnceAsync(long ledgerId, string workerId, CancellationToken cancellationToken)
    {
        var now = Now();
        var ledger = await LoadAsync(ledgerId);
        if (ledger == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        if (ledger.Status == FulfillmentStatusEnum.Success)
        {
            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }

        if (ledger.Status == FulfillmentStatusEnum.Voided)
        {
            return new FulfillmentResult(FulfillmentOutcome.Voided, "已作废");
        }

        if (ledger.Status == FulfillmentStatusEnum.Review)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, ledger.FailureReason ?? "待人工");
        }

        if (ledger.Status == FulfillmentStatusEnum.InFlight && ledger.LeaseUntil > now)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "投递进行中");
        }

        if (ledger.Status == FulfillmentStatusEnum.Pending && ledger.NextRetryAt == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.NotDue, "等待渠道确认后才进入投递");
        }

        if (ledger.Status != FulfillmentStatusEnum.InFlight && ledger.NextRetryAt is long due && due > now)
        {
            return new FulfillmentResult(FulfillmentOutcome.NotDue, "尚未到达重试时间");
        }

        if (!await TryLeaseAsync(ledgerId, workerId, now))
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "账本行正被其他持有者处理");
        }

        try
        {
            var result = await ProcessAsync(ledgerId, workerId, cancellationToken);
            await ReleaseLeaseAsync(ledgerId, workerId);
            return result;
        }
        catch
        {
            // 处理中抛出的异常原样上抛，租约不释放：到期后由后台循环接管，避免同一账本行被立即重复投递。
            throw;
        }
    }

    /// <summary>
    /// 人工补发：转人工的采购或退款意图复位为待投递并立即投递一次。投递次数不清零，
    /// 因此补发后再次被明确拒绝会重新转人工，每次人工补发只换取一次投递。
    /// 退款冻结与订单缺失由退款流程或订单侧处理，不在此复位；人工补偿行不在此复位，需要时另起一次补偿。
    /// </summary>
    public async Task<FulfillmentResult> RetryManuallyAsync(long ledgerId, CancellationToken cancellationToken = default)
    {
        var current = await LoadAsync(ledgerId);
        if (current == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        // 已落定的行按幂等回放：人工补发重复点击不会产生第二次投递。
        if (current.Status == FulfillmentStatusEnum.Success)
        {
            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }

        if (current.Status == FulfillmentStatusEnum.Voided)
        {
            return new FulfillmentResult(FulfillmentOutcome.Voided, "已作废");
        }

        var now = Now();
        var changed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Pending, NextRetryAt = now, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledgerId && row.Status == FulfillmentStatusEnum.Review
                          && row.FailureReason != "refund-freeze" && row.FailureReason != "order-missing"
                          && (row.Type == FulfillmentTypeEnum.Purchase || row.Type == FulfillmentTypeEnum.Refund))
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "当前账本行不允许人工补发");
        }

        return await DispatchAsync(ledgerId, InlineWorker, cancellationToken);
    }

    private async Task<bool> TryLeaseAsync(long ledgerId, string workerId, long now)
    {
        var changed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { LeaseOwner = workerId, LeaseUntil = now + _options.EffectiveLeaseSeconds })
            .Where(row => row.Id == ledgerId && row.LeaseUntil <= now
                          && (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.AwaitingReceipt
                              || row.Status == FulfillmentStatusEnum.InFlight))
            .ExecuteCommandAsync();
        return changed == 1;
    }

    private async Task ReleaseLeaseAsync(long ledgerId, string workerId)
    {
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledgerId && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
    }

    private async Task<FulfillmentResult> ProcessAsync(long ledgerId, string workerId, CancellationToken cancellationToken)
    {
        var now = Now();
        var ledger = await LoadAsync(ledgerId);
        if (ledger == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        var order = await LoadOrderAsync(ledger.OrderId);
        if (order == null)
        {
            return await ReviewAsync(ledger, workerId, "order-missing", null);
        }

        GameAreaEntity area;
        long roleId;
        List<PropertyItemResponse> items;
        try
        {
            var delivered = await RequireDeliverableAsync(order, ledger);
            if (delivered != null)
            {
                return delivered;
            }

            area = await FulfillmentItems.RequireAreaAsync(_db, order);
            roleId = await FulfillmentItems.RequireRoleAsync(_db, order);
            items = FulfillmentItems.Read(order);
        }
        catch (FulfillmentException exception)
        {
            return await ReviewAsync(ledger, workerId, exception.Code, null);
        }

        // 投递中（租约过期被接管）与待核对都只按键核对回执，绝不重投。
        if (ledger.Status == FulfillmentStatusEnum.AwaitingReceipt || ledger.Status == FulfillmentStatusEnum.InFlight)
        {
            var query = new PlayerSendItemQueryRequest { IdempotencyKey = ledger.IdempotencyKey, OrderId = order.OrderId ?? string.Empty, PlayerId = roleId };
            var receiptResponse = await _client.QueryAsync(area, query, cancellationToken);
            return await ApplyVerdictAsync(ledger, order, receiptResponse, workerId, now);
        }

        var claimed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity
            {
                AttemptCount = row.AttemptCount + 1,
                FirstAttemptAt = row.FirstAttemptAt == 0 ? now : row.FirstAttemptAt,
                Status = FulfillmentStatusEnum.InFlight,
            })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId && row.Status == FulfillmentStatusEnum.Pending && row.LeaseUntil > now)
            .ExecuteCommandAsync();
        if (claimed != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "账本行状态已变化");
        }

        ledger.AttemptCount++;
        ledger.FirstAttemptAt = ledger.FirstAttemptAt == 0 ? now : ledger.FirstAttemptAt;
        var response = ledger.Type == FulfillmentTypeEnum.Refund
            ? await _client.RevokeAsync(area, BuildRevokeRequest(ledger, order, roleId, items), cancellationToken)
            : await _client.GrantAsync(area, BuildGrantRequest(ledger, order, roleId, items), cancellationToken);
        return await ApplyVerdictAsync(ledger, order, response, workerId, now);
    }

    /// <summary>
    /// 投递前置门，按账本行类型只有一条规则。返回非空表示无需投递即可落定。
    /// </summary>
    private async Task<FulfillmentResult?> RequireDeliverableAsync(GameOrderEntity order, GameOrderFulfillmentEntity ledger)
    {
        if (ledger.Type == FulfillmentTypeEnum.Refund)
        {
            if (order.Status is not (OrderStatusEnum.Shipped or OrderStatusEnum.Completed))
            {
                throw new FulfillmentException("refund-state-changed", "订单已不在已发货状态，退款扣除待核对");
            }

            return null;
        }

        if (!order.Status.IsPaid())
        {
            throw new FulfillmentException("order-not-paid", "订单未支付");
        }

        if (order.Status is OrderStatusEnum.Shipped or OrderStatusEnum.Completed)
        {
            if (ledger.Type == FulfillmentTypeEnum.Purchase)
            {
                await VoidAsync(ledger, "order-already-shipped");
                return new FulfillmentResult(FulfillmentOutcome.Voided, "订单已发货");
            }

            return null;
        }

        if (order.Status is OrderStatusEnum.InitiateRefund or OrderStatusEnum.RefundAgreement or OrderStatusEnum.Refunded)
        {
            if (ledger.Type == FulfillmentTypeEnum.Purchase && ledger.Status == FulfillmentStatusEnum.Pending)
            {
                throw new FulfillmentException("refund-freeze", "订单已有退款意图");
            }
        }

        // 旧渠道认领路径不写流水：投递前按订单行补记已确认流水，使内联投递、后台领取与人工补发走同一道门；直连流水只由支付确认事务写入。
        if (!order.IsDirectPurchase)
        {
            await ChannelTransactionRecorder.EnsureConfirmedForLegacyAsync(_db, order, 0);
        }

        if (ledger.Type == FulfillmentTypeEnum.Purchase && !await ChannelTransactionRecorder.HasConfirmedAsync(_db, order))
        {
            throw new FulfillmentException("payment-unverified", "订单缺少已确认的渠道流水");
        }

        return null;
    }

    private async Task<FulfillmentResult> ApplyVerdictAsync(GameOrderFulfillmentEntity ledger, GameOrderEntity order, FulfillmentResponse response, string workerId, long now)
    {
        switch (FulfillmentVerdictRules.Classify(response, ledger, order))
        {
            case FulfillmentVerdict.Settle:
                return await SettleAsync(ledger, order, response.Receipt!, response.RawBody ?? string.Empty, workerId);
            case FulfillmentVerdict.Rejected:
                // 人工补偿被明确拒绝立即转人工、不自动重投：操作员可能已另起补偿，自动重投会造成重复发放。
                if (ledger.AttemptCount >= MaxAttemptsFor(ledger.Type))
                {
                    return await ReviewAsync(ledger, workerId, RejectionReason(response), response.RawBody);
                }

                return await ScheduleAsync(ledger, workerId, FulfillmentStatusEnum.Pending, RejectionReason(response), response, now + _options.BackoffFor(ledger.AttemptCount), FulfillmentOutcome.Rejected);
            case FulfillmentVerdict.Review:
                return await ReviewAsync(ledger, workerId, "receipt-mismatch", response.RawBody);
            default:
                if (ledger.FirstAttemptAt > 0 && now - ledger.FirstAttemptAt > _options.ReviewAfterSeconds)
                {
                    return await ReviewAsync(ledger, workerId, "overdue", response.RawBody);
                }

                return await ScheduleAsync(ledger, workerId, FulfillmentStatusEnum.AwaitingReceipt, "receipt-unconfirmed", response, now + _options.BackoffFor(ledger.AttemptCount), FulfillmentOutcome.Retry);
        }
    }

    /// <summary>明确拒绝的投递上限：采购与退款扣除为初次加三次重投，人工补偿只有初次一次。</summary>
    private int MaxAttemptsFor(FulfillmentTypeEnum type)
    {
        return type == FulfillmentTypeEnum.Compensate ? 1 : _options.MaxAttempts;
    }

    private static string RejectionReason(FulfillmentResponse response)
    {
        var reason = string.IsNullOrWhiteSpace(response.Message) ? "游戏服明确拒绝" : response.Message;
        return "rejected: " + reason;
    }

    private async Task<FulfillmentResult> ScheduleAsync(GameOrderFulfillmentEntity ledger, string workerId, FulfillmentStatusEnum status, string reason,
        FulfillmentResponse response, long nextRetryAt, FulfillmentOutcome outcome)
    {
        var changed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity
            {
                Status = status,
                FailureReason = reason,
                ReceiverReceipt = response.RawBody,
                NextRetryAt = nextRetryAt,
                FirstAttemptAt = ledger.FirstAttemptAt,
            })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
        // 租约在请求期间被退款冻结清掉时本次写入不生效；账本行保持原状态，由后台循环按投递中/待核对接管核对。
        return changed == 1
            ? new FulfillmentResult(outcome, reason)
            : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已被其他流程改写，等待核对");
    }

    private async Task<FulfillmentResult> ReviewAsync(GameOrderFulfillmentEntity ledger, string workerId, string reason, string? rawBody)
    {
        var changed = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Review, FailureReason = reason, ReceiverReceipt = rawBody, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
        return changed == 1
            ? new FulfillmentResult(FulfillmentOutcome.Review, reason)
            : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已被其他流程改写，等待核对");
    }

    private async Task VoidAsync(GameOrderFulfillmentEntity ledger, string reason)
    {
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Voided, FailureReason = reason, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledger.Id)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 结算事务：读取订单行与账本行的最新快照并以版本条件认领后入账，与退款登记及并发结算互斥；仍持有租约且未落定的行才允许入账。
    /// 采购入账同时推进订单为已发货并累充；人工补偿只记事实不改订单；退款扣除把订单推进为已退款并扣回累充。
    /// </summary>
    private async Task<FulfillmentResult> SettleAsync(GameOrderFulfillmentEntity ledger, GameOrderEntity order, PlayerSendItemReceiptResponse receipt, string rawBody, string workerId)
    {
        // 版本冲突时回滚后重试，由重新读取到的订单与账本状态决定结果。
        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            await _db.Ado.BeginTranAsync();
            try
            {
                var currentOrder = await ReadOrderAsync(order.Id);
                var current = await ReadLedgerAsync(ledger.Id);
                if (current == null || current.Status is FulfillmentStatusEnum.Success or FulfillmentStatusEnum.Voided or FulfillmentStatusEnum.Review
                    || current.LeaseOwner != workerId)
                {
                    await _db.Ado.CommitTranAsync();
                    return current?.Status == FulfillmentStatusEnum.Success
                        ? new FulfillmentResult(FulfillmentOutcome.Settled, "已入账")
                        : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已变化");
                }

                // 以快照版本认领订单行与账本行：并发结算、退款登记或订单改写在提交前冲突，回滚后按最新状态重试。
                await RowVersionGuard.ConfirmUnchangedAsync(_db, currentOrder);
                await RowVersionGuard.ConfirmUnchangedAsync(_db, current);

                var recorded = await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity
                    {
                        Status = FulfillmentStatusEnum.Success,
                        ReceiptId = receipt.ReceiptId,
                        CommittedAt = receipt.CommittedAt,
                        ReceiverReceipt = rawBody,
                        FailureReason = null!,
                        NextRetryAt = null,
                        LeaseOwner = null,
                        LeaseUntil = 0,
                    })
                    .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
                    .ExecuteCommandAsync();
                if (recorded != 1)
                {
                    throw new InvalidOperationException("账本行已变化，结算回滚");
                }

                if (ledger.Type == FulfillmentTypeEnum.Refund)
                {
                    await SettleRevocationAsync(currentOrder);
                }
                else
                {
                    await SettleGrantAsync(currentOrder, ledger.Type);
                }

                await _db.Ado.CommitTranAsync();
                return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
            }
            catch
            {
                await _db.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);
    }

    /// <summary>采购发放落定：订单仍是未发货时推进为已发货并累充；人工补偿不改订单、不累充。</summary>
    private async Task SettleGrantAsync(GameOrderEntity order, FulfillmentTypeEnum type)
    {
        if (type != FulfillmentTypeEnum.Purchase || order.Status != OrderStatusEnum.NotShipped)
        {
            return;
        }

        var shipped = await _db.Updateable<GameOrderEntity>()
            .SetColumns(row => row.Status == OrderStatusEnum.Shipped)
            .Where(row => row.Id == order.Id && row.Status == OrderStatusEnum.NotShipped)
            .ExecuteCommandAsync();
        if (shipped != 1)
        {
            throw new InvalidOperationException("订单状态已变化，结算回滚");
        }

        if (order.IsSandbox != true)
        {
            await AddRoleAllRechargeAsync(order, checked((int)order.Amount));
        }
    }

    /// <summary>退款扣除落定：订单推进为已退款，正式环境的发放曾累充，此处对称扣回。</summary>
    private async Task SettleRevocationAsync(GameOrderEntity order)
    {
        if (order.Status is OrderStatusEnum.Shipped or OrderStatusEnum.Completed)
        {
            await _db.Updateable<GameOrderEntity>()
                .SetColumns(row => row.Status == OrderStatusEnum.Refunded)
                .Where(row => row.Id == order.Id && (row.Status == OrderStatusEnum.Shipped || row.Status == OrderStatusEnum.Completed))
                .ExecuteCommandAsync();
        }

        if (order.IsSandbox != true && order.Amount > 0)
        {
            await SubtractRoleAllRechargeAsync(order, checked((int)order.Amount));
        }
    }

    /// <summary>
    /// 累充的唯一加法口径：角色按主键、账号与区服三元组同时匹配，数据库侧原子累加。
    /// </summary>
    private async Task AddRoleAllRechargeAsync(GameOrderEntity order, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        var playerId = long.Parse(order.PlayerId, System.Globalization.CultureInfo.InvariantCulture);
        var accountId = long.Parse(order.AccountId, System.Globalization.CultureInfo.InvariantCulture);
        var changed = await _db.Updateable<GameRoleEntity>()
            .SetColumns(row => row.AllRecharge == (row.AllRecharge ?? 0) + amount)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId)
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            throw new InvalidOperationException("发货角色累充写入失败");
        }
    }

    /// <summary>累充的唯一减法口径：与加法同一三元组；累充不足时清零而不阻塞已发生的退款结算。</summary>
    private async Task SubtractRoleAllRechargeAsync(GameOrderEntity order, int amount)
    {
        var playerId = long.Parse(order.PlayerId, System.Globalization.CultureInfo.InvariantCulture);
        var accountId = long.Parse(order.AccountId, System.Globalization.CultureInfo.InvariantCulture);
        var changed = await _db.Updateable<GameRoleEntity>()
            .SetColumns(row => row.AllRecharge == (row.AllRecharge ?? 0) - amount)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId && (row.AllRecharge ?? 0) >= amount)
            .ExecuteCommandAsync();
        if (changed == 1)
        {
            return;
        }

        await _db.Updateable<GameRoleEntity>()
            .SetColumns(row => row.AllRecharge == 0)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId && (row.AllRecharge ?? 0) > 0)
            .ExecuteCommandAsync();
    }

    private async Task<GameOrderEntity> ReadOrderAsync(long orderId)
    {
        return await _db.Queryable<GameOrderEntity>().Where(row => row.Id == orderId).FirstAsync()
               ?? throw new InvalidOperationException("订单不存在，结算回滚");
    }

    private async Task<GameOrderFulfillmentEntity?> ReadLedgerAsync(long ledgerId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.Id == ledgerId).FirstAsync();
    }

    private static PlayerSendItemRequest BuildGrantRequest(GameOrderFulfillmentEntity ledger, GameOrderEntity order, long roleId, List<PropertyItemResponse> items)
    {
        return new PlayerSendItemRequest
        {
            IdempotencyKey = ledger.IdempotencyKey,
            ApplicationId = order.ApplicationId,
            AreaId = order.AreaId,
            OrderId = order.OrderId ?? string.Empty,
            AccountId = order.AccountId ?? string.Empty,
            PlayerId = roleId,
            IsRecharge = true,
            ProductId = order.Sku,
            Items = items,
            Amount = order.Amount,
            Channel = order.Channel ?? string.Empty,
            PayChannel = order.PayChannel ?? string.Empty,
            Platform = order.Platform ?? string.Empty,
            IsSandbox = order.IsSandbox == true,
        };
    }

    private static PlayerRefundOrderRequest BuildRevokeRequest(GameOrderFulfillmentEntity ledger, GameOrderEntity order, long roleId, List<PropertyItemResponse> items)
    {
        return new PlayerRefundOrderRequest
        {
            IdempotencyKey = ledger.IdempotencyKey,
            ApplicationId = order.ApplicationId,
            AreaId = order.AreaId,
            OrderId = order.OrderId ?? string.Empty,
            AccountId = order.AccountId ?? string.Empty,
            RoleId = roleId,
            IsRecharge = true,
            ProductId = order.Sku,
            Items = items,
            Amount = order.Amount,
            Channel = order.Channel ?? string.Empty,
            PayChannel = order.PayChannel ?? string.Empty,
            Platform = order.Platform ?? string.Empty,
            IsSandbox = order.IsSandbox == true,
            Reason = ledger.FailureReason ?? string.Empty,
        };
    }

    private async Task<GameOrderFulfillmentEntity?> LoadAsync(long ledgerId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.Id == ledgerId).FirstAsync();
    }

    private async Task<GameOrderEntity?> LoadOrderAsync(long orderId)
    {
        return await _db.Queryable<GameOrderEntity>().Where(row => row.Id == orderId).FirstAsync();
    }

    private long Now() => _clock.GetUtcNow().ToUnixTimeSeconds();
}
