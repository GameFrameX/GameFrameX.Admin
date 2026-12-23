using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 履约投递器：按租约领取到期意图，向订单绑定区服的游戏服发送签名通知或核对回执，并按应答推进状态。
/// 只有字段匹配的持久回执才结算；传输失败与未知应答一律按原意图退避重试，绝不换键或新发。
/// </summary>
/// <remarks>
/// Fulfillment dispatcher: leases due intents, sends signed notifications or verifies receipts with the game server bound to the order's area,
/// and advances states from the responses. Only a field-matching persistent receipt settles; transport failures and unknown responses are
/// always retried with back-off on the original intent, never with a new key or a new grant.
/// </remarks>
public sealed class PurchaseOrderFulfillmentDispatcher
{
    private const string LedgerProtocol = "purchase-order-v1";

    private readonly ISqlSugarClient _database;
    private readonly PurchaseOrderFulfillmentClient _client;
    private readonly PurchaseOrderContractOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 创建投递器。
    /// </summary>
    /// <remarks>
    /// Creates the dispatcher.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="client">履约协议客户端 / Fulfillment protocol client</param>
    /// <param name="options">契约配置 / Contract options</param>
    /// <param name="clock">时钟 / Clock</param>
    public PurchaseOrderFulfillmentDispatcher(ISqlSugarClient database, PurchaseOrderFulfillmentClient client, PurchaseOrderContractOptions options, TimeProvider clock)
    {
        _database = database;
        _client = client;
        _options = options;
        _clock = clock;
    }

    /// <summary>
    /// 领取并处理到期的意图，返回实际处理的条数。多个实例可并发调用：租约由数据库条件更新仲裁，同一意图同一时刻只有一个持有者。
    /// </summary>
    /// <remarks>
    /// Leases and processes due intents and returns how many were handled. Multiple instances may call concurrently: leases are arbitrated by
    /// conditional database updates so one intent has at most one holder at a time.
    /// </remarks>
    /// <param name="workerId">持有者标识 / Holder identifier</param>
    /// <param name="limit">单次最多领取条数 / Maximum intents to lease per call</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>实际处理条数 / Number of intents handled</returns>
    public async Task<int> DispatchDueAsync(string workerId, int limit = 50, CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var due = await _database.Queryable<GamePurchaseOrderFulfillmentEntity>()
            .Where(intent => (intent.State == PurchaseOrderDeliveryState.Pending || intent.State == PurchaseOrderDeliveryState.AwaitingReceipt || intent.State == PurchaseOrderDeliveryState.InFlight)
                             && intent.NextAttemptAt <= now && intent.LeaseUntil <= now)
            .OrderBy(intent => intent.NextAttemptAt)
            .Take(limit)
            .ToListAsync();
        var handled = 0;
        foreach (var candidate in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var owner = Guid.NewGuid().ToString("N");
            if (!await TryLeaseAsync(candidate.Id, owner, now))
            {
                continue;
            }

            var intent = await _database.Queryable<GamePurchaseOrderFulfillmentEntity>().Where(row => row.Id == candidate.Id).FirstAsync();
            if (intent == null || intent.LeaseOwner != owner)
            {
                continue;
            }

            try
            {
                await ProcessAsync(intent, owner, cancellationToken);
                handled++;
            }
            finally
            {
                await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
                    .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { LeaseOwner = null, LeaseUntil = 0 })
                    .Where(row => row.Id == intent.Id && row.LeaseOwner == owner)
                    .ExecuteCommandAsync();
            }
        }

        return handled;
    }

    private async Task<bool> TryLeaseAsync(long intentId, string workerId, long now)
    {
        var leaseUntil = now + Math.Max(5, _options.FulfillmentLeaseSeconds);
        var affected = await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
            .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { LeaseOwner = workerId, LeaseUntil = leaseUntil })
            .Where(row => row.Id == intentId && row.LeaseUntil <= now
                          && (row.State == PurchaseOrderDeliveryState.Pending || row.State == PurchaseOrderDeliveryState.AwaitingReceipt || row.State == PurchaseOrderDeliveryState.InFlight))
            .ExecuteCommandAsync();
        return affected == 1;
    }

    private async Task ProcessAsync(GamePurchaseOrderFulfillmentEntity intent, string workerId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var order = await _database.Queryable<GamePurchaseOrderEntity>().Where(row => row.Id == intent.PurchaseOrderId).FirstAsync();
        if (order == null)
        {
            await MoveToReviewAsync(intent, order, "order-missing");
            return;
        }

        // 任务本身不能证明验付。核对已确认的同应用、同环境、同商户交易后才允许投递。
        if (order.PaymentState != PurchaseOrderPaymentState.Paid || order.ApplicationId != intent.ApplicationId ||
            order.FulfillmentKey != intent.FulfillmentKey || order.Environment != intent.Environment ||
            !await _database.Queryable<GamePurchaseOrderChannelTransactionEntity>().AnyAsync(t =>
                t.ApplicationId == order.ApplicationId && t.PurchaseOrderId == order.Id && t.Environment == order.Environment &&
                t.Channel == order.Channel && t.MerchantScope == order.MerchantScope && t.ProviderTransactionId == order.ProviderTransactionId &&
                t.AmountMinor == order.AmountMinor && t.Currency == order.Currency && t.Result == PurchaseOrderTransactionResult.Confirmed))
        {
            await MoveToReviewAsync(intent, order, "payment-unverified");
            return;
        }

        // 退款意图先到且尚未授予：冻结意图交人工核对，不自动发放也不自动扣回。
        var frozen = order.RefundState is PurchaseOrderRefundState.Requested or PurchaseOrderRefundState.Confirmed;
        if (frozen && intent.State == PurchaseOrderDeliveryState.Pending)
        {
            await MoveToReviewAsync(intent, order, "refund-freeze");
            return;
        }

        if (intent.State is PurchaseOrderDeliveryState.AwaitingReceipt or PurchaseOrderDeliveryState.InFlight)
        {
            // 应答曾丢失或未知：先按原意图向游戏服核对，持久肯定回执即入账；查无记录或传输失败只继续核对，绝不据此重投。
            var receipt = await _client.QueryReceiptAsync(order, intent, await ResolveBaseUrlAsync(order.AreaId), cancellationToken);
            var receiptVerdict = Classify(receipt, intent, order);
            if (receiptVerdict == Verdict.Settle)
            {
                await SettleAsync(intent, order, receipt.Ack!, receipt.RawBody ?? "{}", workerId);
                return;
            }

            if (frozen && receiptVerdict != Verdict.Review)
            {
                await ScheduleAsync(intent, order, "refund-receipt-unknown", receipt, now);
                return;
            }

            // 只有与原单、发货标识、奖励摘要全部匹配的终局未发放回执才允许重投。
            // 查询本身不占用发货次数。领取的快照已含上次实际投递。
            if (receiptVerdict == Verdict.Rejected)
            {
                var exhausted = intent.AttemptCount >= 4;
                await ScheduleAsync(intent, order, exhausted ? "retry-exhausted" : "rejected", receipt, now,
                    review: exhausted, confirmedFailure: true);
                return;
            }
            await ScheduleAsync(intent, order, receipt.Error ?? "receipt-unconfirmed", receipt, now,
                receiptVerdict == Verdict.Review);
            return;
        }

        if (_client.ResolveTarget(order.ApplicationId, order.Environment, order.AreaId) == null)
        {
            await MoveToReviewAsync(intent, order, "no-signing-target");
            return;
        }

        var catalog = await _database.Queryable<GameOrderCatalogEntity>()
            .Where(row => row.ApplicationId == order.ApplicationId && row.CatalogVersion == order.CatalogVersion).FirstAsync();
        var destination = await ResolveBaseUrlAsync(order.AreaId);
        if (!await MarkAttemptAsync(intent, now)) { return; }
        intent.State = PurchaseOrderDeliveryState.InFlight;
        var response = await _client.SendFulfillAsync(order, intent, catalog?.Digest ?? string.Empty, destination, cancellationToken);
        var verdict = Classify(response, intent, order);
        switch (verdict)
        {
            case Verdict.Settle:
                await SettleAsync(intent, order, response.Ack!, response.RawBody ?? "{}", workerId);
                break;
            case Verdict.Rejected:
                // intent 为领取时快照，数据库中的本次计数已递增。初次加三次重试后只允许授权补发。
                var exhausted = intent.AttemptCount >= 3;
                await ScheduleAsync(intent, order, exhausted ? "retry-exhausted" : "rejected", response, now,
                    review: exhausted, confirmedFailure: true);
                break;
            case Verdict.Retry:
                await ScheduleAsync(intent, order, response.Error ?? "unknown", response, now);
                break;
            default:
                await ScheduleAsync(intent, order, response.Error ?? "rejected", response, now, true);
                break;
        }
    }

    private Verdict Classify(PurchaseOrderFulfillResponse response, GamePurchaseOrderFulfillmentEntity intent, GamePurchaseOrderEntity order)
    {
        if (!response.TransportSucceeded || response.HttpStatus is < 200 or >= 300)
        {
            return Verdict.Retry;
        }

        var ack = response.Ack;
        if (ack == null)
        {
            // 裸 HTTP 200 或无法解析的应答不能结算。
            return Verdict.Retry;
        }

        switch (ack.Code)
        {
            case PurchaseOrderFulfillmentProtocol.CodeGranted:
            case PurchaseOrderFulfillmentProtocol.CodeAlreadyGranted:
                return ack.SchemaVersion == 1 && ack.Final == true && ack.CommittedAt > 0 && ack.Granted == true
                       && long.TryParse(ack.EntitlementRevision, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var revision) && revision > 0
                       && ack.FulfillmentKey == intent.FulfillmentKey
                       && ack.OrderId == order.PublicOrderId
                       && ack.GrantDigest == order.GrantDigest
                       && !string.IsNullOrEmpty(ack.ReceiptId)
                    ? Verdict.Settle
                    : Verdict.Review;
            case PurchaseOrderFulfillmentProtocol.CodeRejected:
                // 鉴权拒绝或缺少订单关联的错误码不能证明该笔采购确定未发放。
                return ack.SchemaVersion == 1 && ack.Final == true && ack.Granted == false &&
                    ack.FulfillmentKey == intent.FulfillmentKey && ack.OrderId == order.PublicOrderId &&
                    ack.GrantDigest == order.GrantDigest ? Verdict.Rejected : Verdict.Review;
            case PurchaseOrderFulfillmentProtocol.CodeUnknown:
                return Verdict.Retry;
            default:
                return Verdict.Review;
        }
    }

    private async Task<bool> MarkAttemptAsync(GamePurchaseOrderFulfillmentEntity intent, long now)
    {
        var changed = await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
            .SetColumns(row => new GamePurchaseOrderFulfillmentEntity
            {
                AttemptCount = row.AttemptCount + 1,
                FirstAttemptAt = row.FirstAttemptAt == 0 ? now : row.FirstAttemptAt,
                State = PurchaseOrderDeliveryState.InFlight,
            })
            .Where(row => row.Id == intent.Id && row.LeaseOwner == intent.LeaseOwner && row.State == intent.State && row.LeaseUntil > now)
            .ExecuteCommandAsync();
        return changed == 1;
    }

    private async Task ScheduleAsync(GamePurchaseOrderFulfillmentEntity intent, GamePurchaseOrderEntity order, string errorCode,
        PurchaseOrderFulfillResponse response, long now, bool review = false, bool confirmedFailure = false)
    {
        var firstAttemptAt = intent.FirstAttemptAt == 0 ? now : intent.FirstAttemptAt;
        if (!confirmedFailure && !review && now - firstAttemptAt > _options.FulfillmentReviewAfterSeconds)
        {
            review = true;
            errorCode = "overdue";
        }

        var retries = _options.FulfillmentRetrySeconds;
        var retryIndex = confirmedFailure && intent.State == PurchaseOrderDeliveryState.AwaitingReceipt
            ? Math.Max(0, intent.AttemptCount - 1) : intent.AttemptCount;
        var delay = retries.Length == 0 ? 30 : retries[Math.Min(retryIndex, retries.Length - 1)];
        var state = review ? PurchaseOrderDeliveryState.Review :
            confirmedFailure ? PurchaseOrderDeliveryState.Pending : PurchaseOrderDeliveryState.AwaitingReceipt;
        var transaction = await _database.Ado.UseTranAsync(async () =>
        {
            var changed = await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity
                {
                    State = state,
                    LastErrorCode = errorCode,
                    LastAckJson = response.RawBody,
                    NextAttemptAt = now + delay,
                    FirstAttemptAt = firstAttemptAt,
                })
                .Where(row => row.Id == intent.Id && row.LeaseOwner == intent.LeaseOwner && row.State == intent.State)
                .ExecuteCommandAsync();
            if (changed == 1 && review)
            {
                await MarkOrderReviewAsync(order, now);
                if (confirmedFailure && errorCode == "retry-exhausted")
                    { await RecordLedgerAsync(intent, order, FulfillmentStatusEnum.Failed, response.RawBody ?? "{}"); }
            }
        });
        if (!transaction.IsSuccess) { throw new InvalidOperationException("履约重试状态和账本写入失败", transaction.ErrorException); }
    }

    private async Task MoveToReviewAsync(GamePurchaseOrderFulfillmentEntity intent, GamePurchaseOrderEntity? order, string errorCode)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var changed = await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
            .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { State = PurchaseOrderDeliveryState.Review, LastErrorCode = errorCode, NextAttemptAt = 0 })
            .Where(row => row.Id == intent.Id && row.LeaseOwner == intent.LeaseOwner && row.State == intent.State)
            .ExecuteCommandAsync();
        if (changed == 1 && order != null)
        {
            await MarkOrderReviewAsync(order, now);
        }
    }

    private async Task MarkOrderReviewAsync(GamePurchaseOrderEntity order, long now)
    {
        await _database.Updateable<GamePurchaseOrderEntity>()
            .SetColumns(row => new GamePurchaseOrderEntity { DeliveryState = PurchaseOrderDeliveryState.Review, UpdateTime = now })
            .Where(row => row.Id == order.Id && row.DeliveryState != PurchaseOrderDeliveryState.Settled)
            .ExecuteCommandAsync();
    }

    /// <summary>明确失败耗尽重试时公开原意图供授权补发，成功后只更新同一账本行。</summary>
    private async Task RecordLedgerAsync(GamePurchaseOrderFulfillmentEntity intent, GamePurchaseOrderEntity order,
        FulfillmentStatusEnum status, string rawAck)
    {
        var existing = await _database.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row =>
            row.ApplicationId == order.ApplicationId && row.IdempotencyKey == intent.FulfillmentKey);
        if (existing != null)
        {
            if (existing.OrderId != order.GameOrderId || existing.DispatchProtocol != LedgerProtocol ||
                existing.Status != FulfillmentStatusEnum.Failed || existing.Type != FulfillmentTypeEnum.Purchase)
                { throw new InvalidOperationException("发货标识与既有账本冲突"); }
            if (status == FulfillmentStatusEnum.Success)
            {
                var changed = await _database.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => new GameOrderFulfillmentEntity
                    {
                        Status = FulfillmentStatusEnum.Success, ReceiverReceipt = rawAck, FailureReason = null!
                    })
                    .Where(row => row.Id == existing.Id && row.Status == FulfillmentStatusEnum.Failed).ExecuteCommandAsync();
                if (changed != 1) { throw new InvalidOperationException("发货账本已变更"); }
            }
            return;
        }
        await _database.Insertable(new GameOrderFulfillmentEntity
            {
                ApplicationId = order.ApplicationId,
                OrderId = order.GameOrderId,
                PayChannel = order.Channel,
                ProviderTransactionId = order.ProviderTransactionId ?? string.Empty,
                Sku = 0,
                PlayerId = order.PlayerId,
                AreaId = order.AreaId,
                AccountId = order.AccountId,
                Amount = checked((uint)order.AmountMinor),
                ItemsJson = order.GrantSpecJson,
                Type = FulfillmentTypeEnum.Purchase,
                Status = status,
                RejectionCount = status == FulfillmentStatusEnum.Failed ? 4 : null,
                FailureReason = status == FulfillmentStatusEnum.Failed ? "retry-exhausted" : null!,
                IdempotencyKey = intent.FulfillmentKey,
                DispatchProtocol = LedgerProtocol,
                ReceiverReceipt = rawAck,
                OperatorId = 0,
            }).ExecuteCommandAsync();
    }

    private async Task SettleAsync(GamePurchaseOrderFulfillmentEntity intent, GamePurchaseOrderEntity order,
        PurchaseOrderFulfillAcknowledgement ack, string rawAck, string workerId)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        await _database.Ado.BeginTranAsync();
        try
        {
            // 只有仍持有租约且尚未结算的意图可以入账，防止接管者与原持有者双写。
            var settled = await _database.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity
                {
                    State = PurchaseOrderDeliveryState.Settled,
                    ReceiptId = ack.ReceiptId,
                    EntitlementRevision = ack.EntitlementRevision,
                    LastAckJson = rawAck,
                    LastErrorCode = null,
                    NextAttemptAt = 0,
                })
                .Where(row => row.Id == intent.Id && row.LeaseOwner == workerId && row.State == intent.State)
                .ExecuteCommandAsync();
            if (settled != 1)
            {
                await _database.Ado.CommitTranAsync();
                return;
            }

            await _database.Updateable<GamePurchaseOrderEntity>()
                .SetColumns(row => new GamePurchaseOrderEntity
                {
                    DeliveryState = PurchaseOrderDeliveryState.Settled,
                    ReceiptId = ack.ReceiptId,
                    EntitlementRevision = ack.EntitlementRevision,
                    ReceiptJson = rawAck,
                    UpdateTime = now,
                })
                .Where(row => row.Id == order.Id)
                .ExecuteCommandAsync();
            await _database.Updateable<GameOrderEntity>()
                .SetColumns(row => row.Status == OrderStatusEnum.Shipped)
                .Where(row => row.Id == order.GameOrderId && row.ApplicationId == order.ApplicationId)
                .ExecuteCommandAsync();
            if (order.Environment == PurchaseOrderEnvironment.Release)
            {
                var playerId = long.Parse(order.PlayerId, System.Globalization.CultureInfo.InvariantCulture);
                var userId = long.Parse(order.AccountId, System.Globalization.CultureInfo.InvariantCulture);
                var credit = checked((int)order.AmountMinor);
                var updated = await _database.Updateable<GameRoleEntity>()
                    .SetColumns(row => row.AllRecharge == (row.AllRecharge ?? 0) + credit)
                    .Where(row => row.Id == playerId && row.UserId == userId && row.AreaId == order.AreaId).ExecuteCommandAsync();
                if (updated != 1) { throw new InvalidOperationException("发货角色累充写入失败"); }
            }

            await RecordLedgerAsync(intent, order, FulfillmentStatusEnum.Success, rawAck);
            await _database.Ado.CommitTranAsync();
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    private async Task<string> ResolveBaseUrlAsync(long areaId)
    {
        var url = await _database.Queryable<GameAreaEntity>().Where(row => row.Id == areaId).Select(row => row.HttpManageUrl).FirstAsync();
        return url ?? string.Empty;
    }

    private enum Verdict
    {
        Settle,
        Retry,
        Rejected,
        Review,
    }
}
