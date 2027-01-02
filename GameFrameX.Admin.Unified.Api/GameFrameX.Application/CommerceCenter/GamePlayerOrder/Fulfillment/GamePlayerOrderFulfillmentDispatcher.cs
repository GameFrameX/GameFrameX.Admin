using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Logger;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 唯一的发货投递器。按租约领取账本行，向订单所属区服的游戏服发放、核对或扣除，并按回执推进状态。
/// 回调内联调用与后台循环调用走同一条路径；同一账本行同一时刻只有一个租约持有者。
/// 只有字段全等的终局回执才允许在同一事务内落定账本、订单与角色累充。
/// </summary>
public sealed class GamePlayerOrderFulfillmentDispatcher : IScopedDependency
{
    /// <summary>回调内联投递使用的持有者标识。</summary>
    public const string InlineWorker = "inline";

    private readonly ISqlSugarClient _db;
    private readonly FulfillmentClient _client;
    private readonly FulfillmentOptions _options;
    private readonly TimeProvider _clock;
    private readonly GamePlayerOrderFulfillmentIntentService _intents;

    public GamePlayerOrderFulfillmentDispatcher(ISqlSugarClient db, FulfillmentClient client, FulfillmentOptions options, TimeProvider clock, GamePlayerOrderFulfillmentIntentService intents)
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
        var due = await _db.Queryable<GamePlayerOrderFulfillmentEntity>()
            .Where(row => (row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending || row.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt
                                                                                      || row.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight)
                          && (((row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending || row.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt) && row.NextRetryAt <= now)
                              || (row.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight && (row.NextRetryAt == null || row.NextRetryAt <= now)))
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

            using (var trace = new ClientRequestTrace(Guid.NewGuid().ToString("N"), "GamePlayerOrder.Fulfillment"))
            {
                try
                {
                    trace.Step("后台处理履约任务", $"账本主键={ledgerId}");
                    var result = await ProcessAsync(ledgerId, workerId, cancellationToken);
                    handled++;
                    trace.Step("释放履约租约", $"履约结果={result.Outcome}");
                    await ReleaseLeaseAsync(ledgerId, workerId);
                    trace.Write("履约任务结束");
                }
                catch (Exception exception)
                {
                    // 不释放失败任务的租约，到期后由后台循环接管。
                    trace.Failure(exception);
                    throw;
                }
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
        GamePlayerOrderFulfillmentEntity ledger;
        try
        {
            var order = await LoadOrderAsync(orderId);
            if (order == null || !order.Status.IsPaid())
            {
                return new FulfillmentResult(FulfillmentOutcome.Review, "订单未支付");
            }

            ClientRequestTrace.Current?.Step("确保发货意图");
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
        ClientRequestTrace.Current?.Step("尝试领取履约任务", $"账本主键={ledgerId}");
        while (true)
        {
            var result = await DispatchOnceAsync(ledgerId, workerId, cancellationToken);
            if (result.Outcome != FulfillmentOutcome.Busy || started.Elapsed >= ConcurrentDispatchWait)
            {
                return result;
            }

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

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Success)
        {
            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Voided)
        {
            return new FulfillmentResult(FulfillmentOutcome.Voided, "已作废");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Review)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, ledger.FailureReason ?? "待人工");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight && ledger.LeaseUntil > now)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "投递进行中");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Pending && ledger.NextRetryAt == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.NotDue, "等待渠道确认后才进入投递");
        }

        if (ledger.Status != GamePlayerOrderFulfillmentStatusEnum.InFlight && ledger.NextRetryAt is long due && due > now)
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
    /// 人工补发：只对「可重投」的待人工行（投递前置门失败、或本地确认未发送）复位为待投递并立即投递一次，投递次数不清零，
    /// 因此补发后再次发送前失败会重新转人工，每次人工补发只换取一次投递。结果不明的行（待核对、投递中、超时未查到回执、回执不符）
    /// 绝不重投，只返回原因；退款冻结与订单缺失由退款流程或订单侧处理；人工补偿行不在此复位，需要时另起一次补偿。
    /// 再投判定只看账本事实（<see cref="FulfillmentReasons.Classify"/> 是唯一判定处）；并发 resend 由条件更新仲裁，至多一方把行复位。
    /// </summary>
    public async Task<FulfillmentResult> RetryManuallyAsync(long ledgerId, CancellationToken cancellationToken = default)
    {
        var current = await LoadAsync(ledgerId);
        if (current == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        // 已落定的行按幂等回放：人工补发重复点击不会产生第二次投递。
        if (current.Status == GamePlayerOrderFulfillmentStatusEnum.Success)
        {
            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }

        if (current.Status == GamePlayerOrderFulfillmentStatusEnum.Voided)
        {
            return new FulfillmentResult(FulfillmentOutcome.Voided, "已作废");
        }

        if (current.Status != GamePlayerOrderFulfillmentStatusEnum.Review || FulfillmentReasons.Classify(current) != FulfillmentReasons.Disposition.Redeliverable
                                                                          || (current.Type != GamePlayerOrderFulfillmentTypeEnum.Purchase && current.Type != GamePlayerOrderFulfillmentTypeEnum.Refund))
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, RedeliveryRefusal(current));
        }

        var now = Now();
        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Pending, NextRetryAt = now, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledgerId && row.Status == GamePlayerOrderFulfillmentStatusEnum.Review && row.ConsumedNegativeReceipts == null && row.FailureReason == current.FailureReason && row.AttemptCount == current.AttemptCount && row.LeaseUntil <= now)
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "当前账本行不允许人工补发");
        }

        return await DispatchAsync(ledgerId, InlineWorker, cancellationToken);
    }

    /// <summary>
    /// 人工核对：只按意图键查询回执，绝不投递。已落定的行幂等回放；待核对与投递中的行立即查询并按回执推进；
    /// 其余行（发放意图、待人工）查询后若未落定则还原原状态与原因，不改变它的可操作性——结果不明的行核对后仍然只能核对，
    /// 可重投的行核对后仍可重发。只有查到字段全等的终局回执才结算，迟到回执由此恰好入账一次；否定回执转为只核对。
    /// </summary>
    public async Task<FulfillmentResult> ReconcileAsync(long ledgerId, string workerId, CancellationToken cancellationToken = default)
    {
        var ledger = await LoadAsync(ledgerId);
        if (ledger == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Success)
        {
            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }

        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Voided)
        {
            return new FulfillmentResult(FulfillmentOutcome.Voided, "已作废");
        }

        var now = Now();
        // 发放意图与待人工行查询后要还原，先记下原状态；待人工行由条件更新转为待核对并取得租约，其余行直接取租约。
        var restore = ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Pending && FulfillmentReasons.Classify(ledger) == FulfillmentReasons.Disposition.ReconcileOnly
            ? new LedgerState(GamePlayerOrderFulfillmentStatusEnum.Review, FulfillmentReasons.OutcomeUnknown, null)
            : new LedgerState(ledger.Status, ledger.FailureReason, ledger.NextRetryAt);
        if (!await TryLeaseForReconcileAsync(ledger, workerId, now))
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "账本行正被其他持有者处理");
        }

        try
        {
            var result = await QueryAsync(ledger, workerId, now, restore, cancellationToken);
            await ReleaseLeaseAsync(ledgerId, workerId);
            return result;
        }
        catch
        {
            // 处理中抛出的异常原样上抛，租约不释放：到期后由后台循环接管。
            throw;
        }
    }

    /// <summary>人工补发被拒绝时的说明；稳定错误码由服务层按分类给出。</summary>
    private static string RedeliveryRefusal(GamePlayerOrderFulfillmentEntity ledger)
    {
        switch (FulfillmentReasons.Classify(ledger))
        {
            case FulfillmentReasons.Disposition.ReconcileOnly:
                return "发货结果不明，只能核对回执，不能重新投递";
            case FulfillmentReasons.Disposition.Blocked:
                return "退款冻结或订单缺失的账本行不允许补发";
            default:
                return ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Compensate ? "人工补偿行不复位，需要时另起一次补偿" : "当前账本行不允许人工补发";
        }
    }

    private async Task<bool> TryLeaseAsync(long ledgerId, string workerId, long now)
    {
        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { LeaseOwner = workerId, LeaseUntil = now + _options.EffectiveLeaseSeconds })
            .Where(row => row.Id == ledgerId && row.LeaseUntil <= now
                                             && (row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending || row.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt
                                                                                                            || row.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight))
            .ExecuteCommandAsync();
        return changed == 1;
    }

    private async Task ReleaseLeaseAsync(long ledgerId, string workerId)
    {
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { LeaseOwner = null, LeaseUntil = 0 })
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
        ClientRequestTrace.Current?.Write($"履约订单 OrderId={order?.OrderId} 状态={order?.Status}");
        if (order == null)
        {
            return await ReviewAsync(ledger, workerId, FulfillmentReasons.OrderMissing, null);
        }

        // 旧版可能按否定回执授权了补发。先隔离历史不明的排期，再处理前置门，避免改写成可重试原因。
        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Pending && FulfillmentReasons.Classify(ledger) == FulfillmentReasons.Disposition.ReconcileOnly)
        {
            return await ReviewAsync(ledger, workerId, FulfillmentReasons.OutcomeUnknown, ledger.ReceiverReceipt);
        }

        ClientRequestTrace.Current?.Step("检查履约订单和区服");
        var preparation = await PrepareAsync(ledger, order, workerId, FulfillmentReasons.Classify(ledger) == FulfillmentReasons.Disposition.ReconcileOnly);
        if (preparation.Blocked != null)
        {
            return preparation.Blocked;
        }

        // 投递中（租约过期被接管）与待核对都只按键核对回执，绝不重投。
        if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt || ledger.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight)
        {
            return await QueryAndApplyAsync(ledger, order, preparation.Area!, preparation.PlayerId, workerId, now, null, cancellationToken);
        }

        var itemsJson = FulfillmentItems.ToJson(preparation.Items);
        now = Now();
        var attemptLease = Guid.NewGuid().ToString("N");
        var claimed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity
            {
                ItemsJson = itemsJson,
                AttemptCount = row.AttemptCount + 1,
                LastAttemptAt = now,
                LastAttemptCompletedAt = 0,
                LastAttemptLease = attemptLease,
                FirstAttemptAt = row.FirstAttemptAt == 0 ? now : row.FirstAttemptAt,
                Status = GamePlayerOrderFulfillmentStatusEnum.InFlight
            })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId && row.Status == GamePlayerOrderFulfillmentStatusEnum.Pending && row.LeaseUntil > now
                          && row.AttemptCount == ledger.AttemptCount && row.FailureReason == ledger.FailureReason && row.ConsumedNegativeReceipts == null)
            .ExecuteCommandAsync();
        if (claimed != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "账本行状态已变化");
        }

        ledger.ItemsJson = itemsJson;
        ledger.AttemptCount++;
        ledger.Status = GamePlayerOrderFulfillmentStatusEnum.InFlight;
        ledger.LastAttemptAt = now;
        ledger.LastAttemptLease = attemptLease;
        ledger.FirstAttemptAt = ledger.FirstAttemptAt == 0 ? now : ledger.FirstAttemptAt;
        var isRefund = ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Refund;
        ClientRequestTrace.Current?.Step(isRefund ? "请求游戏服扣回" : "请求游戏服发货", $"OrderId={order.OrderId}");
        var response = isRefund
            ? await _client.RevokeAsync(preparation.Area!, BuildRevokeRequest(ledger, order, preparation.PlayerId, preparation.ProductId, preparation.Items), cancellationToken)
            : await _client.GrantAsync(preparation.Area!, await BuildGrantRequestAsync(ledger, order, preparation.PlayerId, preparation.ProductId, preparation.Items), cancellationToken);

        // 请求期间崩溃、失租或被接管时保留零值。查询不能替投递补记完成时间。
        var completedAt = Now();
        var recorded = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { LastAttemptCompletedAt = completedAt })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId && row.LeaseUntil > completedAt
                          && row.Status == GamePlayerOrderFulfillmentStatusEnum.InFlight && row.LastAttemptLease == attemptLease
                          && row.AttemptCount == ledger.AttemptCount && row.LastAttemptCompletedAt == 0)
            .ExecuteCommandAsync();
        if (recorded != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "投递期间账本已变化");
        }

        ledger.LastAttemptCompletedAt = completedAt;
        ClientRequestTrace.Current?.Step("处理游戏服履约回执");
        return await ApplyVerdictAsync(ledger, order, response, workerId, completedAt, isRefund ? FulfillmentOperation.Revoke : FulfillmentOperation.Grant);
    }

    /// <summary>
    /// 投递前置门与目标解析，后台领取、内联投递与人工核对共用一条规则。结果不明的行（待核对、投递中、超时未查到回执）
    /// 在核对阶段前置门失败时，仍无法确认请求是否已到达游戏服，只写 outcome-unknown，绝不写成可重投的原因。
    /// 商品编号在区服确认配置了游戏服之后校验：走数字协议的报文 ProductId 必须由订单编号无损转换（兜底校验，意图占位时已先行校验），
    /// 不满足即转人工且不发出任何请求；无服订单在此之前已按 target-invalid 转人工，其 string 商品编号不做数字校验。
    /// </summary>
    private async Task<Preparation> PrepareAsync(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, string workerId, bool unknownBefore)
    {
        try
        {
            var delivered = await RequireDeliverableAsync(order, ledger);
            if (delivered != null)
            {
                return new Preparation(null, 0, new List<PropertyItemResponse>(), delivered, 0);
            }

            var area = await FulfillmentItems.RequireAreaAsync(_db, order);
            if (!FulfillmentProductId.TryToWireProductId(order.ProductId, out var productId))
            {
                throw new FulfillmentException(FulfillmentReasons.InvalidProductId, "订单商品编号不是规范正整数，无法无损转换为游戏服协议的 ProductId");
            }

            var playerId = await FulfillmentItems.RequirePlayerAsync(_db, order);
            var items = FulfillmentItems.Read(order);
            return new Preparation(area, playerId, items, null, productId);
        }
        catch (FulfillmentException exception)
        {
            if (unknownBefore)
            {
                LogHelper.Warning($"结果不明的账本行前置门失败，保持只核对：ledger={ledger.Id}, gate={exception.Code}");
            }

            return new Preparation(null, 0, new List<PropertyItemResponse>(), await ReviewAsync(ledger, workerId, unknownBefore ? FulfillmentReasons.OutcomeUnknown : exception.Code, null), 0);
        }
    }

    /// <summary>核对的主体：重读账本行与订单、过前置门、按键查询回执；发放意图与待人工行查询未落定时还原原状态。</summary>
    private async Task<FulfillmentResult> QueryAsync(GamePlayerOrderFulfillmentEntity before, string workerId, long now, LedgerState? restore, CancellationToken cancellationToken)
    {
        var ledger = await LoadAsync(before.Id);
        if (ledger == null)
        {
            return new FulfillmentResult(FulfillmentOutcome.Review, "账本行不存在");
        }

        var order = await LoadOrderAsync(ledger.OrderId);
        ClientRequestTrace.Current?.Write($"履约订单 OrderId={order?.OrderId} 状态={order?.Status}");
        if (order == null)
        {
            return await ReviewAsync(ledger, workerId, FulfillmentReasons.OrderMissing, null);
        }

        // 待人工行已被转为待核对并取得租约，是否「结果不明」以查询前的分类为准。
        var unknownBefore = restore == null || FulfillmentReasons.Classify(before) == FulfillmentReasons.Disposition.ReconcileOnly;
        ClientRequestTrace.Current?.Step("检查履约订单和区服");
        var preparation = await PrepareAsync(ledger, order, workerId, unknownBefore);
        if (preparation.Blocked != null)
        {
            return preparation.Blocked;
        }

        return await QueryAndApplyAsync(ledger, order, preparation.Area!, preparation.PlayerId, workerId, now, restore, cancellationToken);
    }

    /// <summary>
    /// 按键查询回执并按分类推进，绝不投递。后台接管（restore 为空）时沿用退避与超时规则；
    /// 人工核对（restore 非空）时不改变可操作性：终局回执入账、回执不符还原、否定回执转为只核对、未查到回执则还原原状态。
    /// </summary>
    private async Task<FulfillmentResult> QueryAndApplyAsync(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, GameAreaEntity area, long playerId, string workerId, long now,
        LedgerState? restore, CancellationToken cancellationToken)
    {
        var query = new GamePlayerOrderQueryDeliveryRequest { IdempotencyKey = ledger.IdempotencyKey, OrderId = order.OrderId ?? string.Empty, PlayerId = playerId, GrantDigest = IntentDigest(ledger) };
        ClientRequestTrace.Current?.Step("查询游戏服履约结果");
        var response = await _client.QueryAsync(area, query, cancellationToken);
        var verdict = FulfillmentVerdictRules.Classify(response, ledger, order, FulfillmentOperation.Query, IntentDigest(ledger));
        if (verdict == FulfillmentVerdict.Negative)
        {
            return await ReviewAsync(ledger, workerId, FulfillmentReasons.OutcomeUnknown, response.RawBody);
        }

        if (restore == null)
        {
            ClientRequestTrace.Current?.Step("处理游戏服履约回执");
            return await ApplyVerdictAsync(ledger, order, response, workerId, now, FulfillmentOperation.Query);
        }

        switch (verdict)
        {
            case FulfillmentVerdict.Settle:
                return await SettleAsync(ledger, order, response.Receipt!, response.RawBody ?? string.Empty, workerId);
            case FulfillmentVerdict.Review:
                return await ReviewAsync(ledger, workerId, FulfillmentReasons.ReceiptMismatch, response.RawBody);
            default:
                return await RestoreAsync(ledger.Id, workerId, restore, response.RawBody);
        }
    }

    /// <summary>人工核对未落定：还原查询前的状态、原因与重试时刻并释放租约，账本行的可操作性不变。</summary>
    private async Task<FulfillmentResult> RestoreAsync(long ledgerId, string workerId, LedgerState state, string? rawBody)
    {
        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity
            {
                Status = state.Status,
                FailureReason = state.FailureReason!,
                ReceiverReceipt = rawBody,
                NextRetryAt = state.NextRetryAt,
                LeaseOwner = null,
                LeaseUntil = 0
            })
            .Where(row => row.Id == ledgerId && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            return new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已被其他流程改写，等待核对");
        }

        return new FulfillmentResult(FulfillmentOutcome.Review, state.Status == GamePlayerOrderFulfillmentStatusEnum.Pending
            ? "核对完成：游戏服没有该意图的回执，发放意图保持待投递"
            : "核对完成：未查到回执，结果仍不明，只能继续核对");
    }

    /// <summary>核对的租约：待人工行按条件更新转为待核对（同一行至多一个核对者），其余行沿用投递租约。</summary>
    private async Task<bool> TryLeaseForReconcileAsync(GamePlayerOrderFulfillmentEntity ledger, string workerId, long now)
    {
        if (ledger.Status != GamePlayerOrderFulfillmentStatusEnum.Review)
        {
            return await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                .SetColumns(row => new GamePlayerOrderFulfillmentEntity { LeaseOwner = workerId, LeaseUntil = now + _options.EffectiveLeaseSeconds })
                .Where(row => row.Id == ledger.Id && row.Status == ledger.Status && row.AttemptCount == ledger.AttemptCount && row.LeaseUntil <= now)
                .ExecuteCommandAsync() == 1;
        }

        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, NextRetryAt = now, LeaseOwner = workerId, LeaseUntil = now + _options.EffectiveLeaseSeconds })
            .Where(row => row.Id == ledger.Id && row.Status == GamePlayerOrderFulfillmentStatusEnum.Review && row.FailureReason == ledger.FailureReason && row.AttemptCount == ledger.AttemptCount && row.LeaseUntil <= now)
            .ExecuteCommandAsync();
        return changed == 1;
    }

    /// <summary>
    /// 投递前置门，按账本行类型只有一条规则。返回非空表示无需投递即可落定。
    /// </summary>
    private async Task<FulfillmentResult?> RequireDeliverableAsync(GamePlayerOrderEntity order, GamePlayerOrderFulfillmentEntity ledger)
    {
        if (ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Refund)
        {
            if (order.Status is not (GamePlayerOrderStatusEnum.Shipped or GamePlayerOrderStatusEnum.Completed))
            {
                throw new FulfillmentException(FulfillmentReasons.RefundStateChanged, "订单已不在已发货状态，退款扣除待核对");
            }

            return null;
        }

        if (!order.Status.IsPaid())
        {
            throw new FulfillmentException(FulfillmentReasons.OrderNotPaid, "订单未支付");
        }

        if (order.Status is GamePlayerOrderStatusEnum.Shipped or GamePlayerOrderStatusEnum.Completed)
        {
            if (ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase)
            {
                await VoidAsync(ledger, FulfillmentReasons.OrderAlreadyShipped);
                return new FulfillmentResult(FulfillmentOutcome.Voided, "订单已发货");
            }

            return null;
        }

        if (order.Status is GamePlayerOrderStatusEnum.InitiateRefund or GamePlayerOrderStatusEnum.RefundAgreement or GamePlayerOrderStatusEnum.Refunded)
        {
            if (ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase && ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Pending)
            {
                throw new FulfillmentException(FulfillmentReasons.RefundFreeze, "订单已有退款意图");
            }
        }

        if (ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase && !await ChannelTransactionRecorder.HasConfirmedAsync(_db, order))
        {
            throw new FulfillmentException(FulfillmentReasons.PaymentUnverified, "订单缺少已确认的渠道流水");
        }

        return null;
    }

    private async Task<FulfillmentResult> ApplyVerdictAsync(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, FulfillmentResponse response, string workerId, long now,
        FulfillmentOperation operation)
    {
        switch (FulfillmentVerdictRules.Classify(response, ledger, order, operation, IntentDigest(ledger)))
        {
            case FulfillmentVerdict.Settle:
                return await SettleAsync(ledger, order, response.Receipt!, response.RawBody ?? string.Empty, workerId);
            case FulfillmentVerdict.Negative:
                return await ReviewAsync(ledger, workerId, FulfillmentReasons.OutcomeUnknown, response.RawBody);
            case FulfillmentVerdict.Rejected:
                return await RejectAsync(ledger, workerId, response, now);
            case FulfillmentVerdict.Review:
                return await ReviewAsync(ledger, workerId, FulfillmentReasons.ReceiptMismatch, response.RawBody);
            default:
                if (ledger.FirstAttemptAt > 0 && now - ledger.FirstAttemptAt > _options.ReviewAfterSeconds)
                {
                    return await ReviewAsync(ledger, workerId, FulfillmentReasons.Overdue, response.RawBody);
                }

                return await ScheduleAsync(ledger, workerId, GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, FulfillmentReasons.ReceiptUnconfirmed, response, now + _options.BackoffFor(ledger.AttemptCount),
                    FulfillmentOutcome.Retry, "结果未知，已安排核对回执");
        }
    }

    /// <summary>仅发送前失败能到达这里。未发送的尝试累积至上限后由人工复位。</summary>
    private async Task<FulfillmentResult> RejectAsync(GamePlayerOrderFulfillmentEntity ledger, string workerId, FulfillmentResponse response, long now)
    {
        var message = "请求未发出：" + response.Error;
        if (ledger.AttemptCount >= MaxAttemptsFor(ledger.Type))
        {
            return await ReviewAsync(ledger, workerId, FulfillmentReasons.NotSentExhausted, null, message);
        }

        return await ScheduleAsync(ledger, workerId, GamePlayerOrderFulfillmentStatusEnum.Pending, FulfillmentReasons.NotSent, response,
            now + _options.BackoffFor(ledger.AttemptCount), FulfillmentOutcome.Rejected, message);
    }

    private int MaxAttemptsFor(GamePlayerOrderFulfillmentTypeEnum type)
    {
        return type == GamePlayerOrderFulfillmentTypeEnum.Compensate ? 1 : _options.MaxAttempts;
    }

    private async Task<FulfillmentResult> ScheduleAsync(GamePlayerOrderFulfillmentEntity ledger, string workerId, GamePlayerOrderFulfillmentStatusEnum status, string reason,
        FulfillmentResponse response, long nextRetryAt, FulfillmentOutcome outcome, string message)
    {
        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity
            {
                Status = status,
                FailureReason = reason,
                ReceiverReceipt = response.RawBody,
                NextRetryAt = nextRetryAt,
                FirstAttemptAt = ledger.FirstAttemptAt
            })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
        // 租约在请求期间被退款冻结清掉时本次写入不生效；账本行保持原状态，由后台循环按投递中/待核对接管核对。
        return changed == 1
            ? new FulfillmentResult(outcome, message)
            : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已被其他流程改写，等待核对");
    }

    private async Task<FulfillmentResult> ReviewAsync(GamePlayerOrderFulfillmentEntity ledger, string workerId, string reason, string? rawBody, string? message = null)
    {
        var changed = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Review, FailureReason = reason, ReceiverReceipt = rawBody, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
            .ExecuteCommandAsync();
        return changed == 1
            ? new FulfillmentResult(FulfillmentOutcome.Review, message ?? reason)
            : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已被其他流程改写，等待核对");
    }

    /// <summary>人工核对前的账本行状态，查询未落定时据此还原。</summary>
    private sealed record LedgerState(GamePlayerOrderFulfillmentStatusEnum Status, string? FailureReason, long? NextRetryAt);

    /// <summary>前置门与目标解析结果：<see cref="Blocked"/> 非空表示无需投递即可落定（已作废或已转人工）；<see cref="ProductId"/> 为订单商品编号无损转换出的线协议正 long。</summary>
    private sealed record Preparation(GameAreaEntity? Area, long PlayerId, List<PropertyItemResponse> Items, FulfillmentResult? Blocked, long ProductId);

    private async Task VoidAsync(GamePlayerOrderFulfillmentEntity ledger, string reason)
    {
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Voided, FailureReason = reason, NextRetryAt = null, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.Id == ledger.Id)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 结算事务：读取订单行与账本行的最新快照并以版本条件认领后入账，与退款登记及并发结算互斥；仍持有租约且未落定的行才允许入账。
    /// 采购入账同时推进订单为已发货并累充；人工补偿只记事实不改订单；退款扣除把订单推进为已退款并扣回累充。
    /// </summary>
    private async Task<FulfillmentResult> SettleAsync(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, GamePlayerOrderDeliveryReceiptResponse receipt, string rawBody, string workerId)
    {
        // 版本冲突时回滚后重试，由重新读取到的订单与账本状态决定结果。
        return await SqlSugarTransactionRunner.ExecuteMainAsync(_db, async () =>
        {
            var currentOrder = await ReadOrderAsync(order.Id);
            var current = await ReadLedgerAsync(ledger.Id);
            if (current == null || current.Status is GamePlayerOrderFulfillmentStatusEnum.Success or GamePlayerOrderFulfillmentStatusEnum.Voided or GamePlayerOrderFulfillmentStatusEnum.Review
                                || current.LeaseOwner != workerId)
            {
                return current?.Status == GamePlayerOrderFulfillmentStatusEnum.Success
                    ? new FulfillmentResult(FulfillmentOutcome.Settled, "已入账")
                    : new FulfillmentResult(FulfillmentOutcome.Busy, "账本行已变化");
            }

            // 以快照版本认领订单行与账本行：并发结算、退款登记或订单改写在提交前冲突，回滚后按最新状态重试。
            await RowVersionGuard.ConfirmUnchangedAsync(_db, currentOrder);
            await RowVersionGuard.ConfirmUnchangedAsync(_db, current);

            var recorded = await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
                .SetColumns(row => new GamePlayerOrderFulfillmentEntity
                {
                    Status = GamePlayerOrderFulfillmentStatusEnum.Success,
                    ReceiptId = receipt.ReceiptId,
                    CommittedAt = receipt.CommittedAt,
                    ReceiverReceipt = rawBody,
                    FailureReason = null!,
                    NextRetryAt = null,
                    LeaseOwner = null,
                    LeaseUntil = 0
                })
                .Where(row => row.Id == ledger.Id && row.LeaseOwner == workerId)
                .ExecuteCommandAsync();
            if (recorded != 1)
            {
                throw new InvalidOperationException("账本行已变化，结算回滚");
            }

            if (ledger.Type == GamePlayerOrderFulfillmentTypeEnum.Refund)
            {
                await SettleRevocationAsync(currentOrder);
            }
            else
            {
                await SettleGrantAsync(currentOrder, ledger.Type);
            }

            return new FulfillmentResult(FulfillmentOutcome.Settled, "已入账");
        }, OptimisticRetry.IsVersionConflict);
    }

    /// <summary>采购发放落定：订单仍是未发货时推进为已发货并累充；人工补偿不改订单、不累充。</summary>
    private async Task SettleGrantAsync(GamePlayerOrderEntity order, GamePlayerOrderFulfillmentTypeEnum type)
    {
        if (type != GamePlayerOrderFulfillmentTypeEnum.Purchase || order.Status != GamePlayerOrderStatusEnum.NotShipped)
        {
            return;
        }

        var shipped = await _db.Updateable<GamePlayerOrderEntity>()
            .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Shipped)
            .Where(row => row.Id == order.Id && row.Status == GamePlayerOrderStatusEnum.NotShipped)
            .ExecuteCommandAsync();
        if (shipped != 1)
        {
            throw new InvalidOperationException("订单状态已变化，结算回滚");
        }

        if (order.IsSandbox != true)
        {
            await AddPlayerAllRechargeAsync(order, checked((int)order.Amount));
        }
    }

    /// <summary>退款扣除落定：订单推进为已退款，正式环境的发放曾累充，此处对称扣回。</summary>
    private async Task SettleRevocationAsync(GamePlayerOrderEntity order)
    {
        if (order.Status is GamePlayerOrderStatusEnum.Shipped or GamePlayerOrderStatusEnum.Completed)
        {
            await _db.Updateable<GamePlayerOrderEntity>()
                .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Refunded)
                .Where(row => row.Id == order.Id && (row.Status == GamePlayerOrderStatusEnum.Shipped || row.Status == GamePlayerOrderStatusEnum.Completed))
                .ExecuteCommandAsync();
        }

        if (order.IsSandbox != true && order.Amount > 0)
        {
            await SubtractPlayerAllRechargeAsync(order, checked((int)order.Amount));
        }
    }

    /// <summary>
    /// 累充的唯一加法口径：角色按主键、账号与区服三元组同时匹配，数据库侧原子累加。
    /// </summary>
    private async Task AddPlayerAllRechargeAsync(GamePlayerOrderEntity order, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        var playerId = long.Parse(order.PlayerId, System.Globalization.CultureInfo.InvariantCulture);
        var accountId = long.Parse(order.AccountId, System.Globalization.CultureInfo.InvariantCulture);
        var changed = await _db.Updateable<GamePlayerEntity>()
            .SetColumns(row => row.AllRecharge == (row.AllRecharge ?? 0) + amount)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId)
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            throw new InvalidOperationException("发货角色累充写入失败");
        }
    }

    /// <summary>累充的唯一减法口径：与加法同一三元组；累充不足时清零而不阻塞已发生的退款结算。</summary>
    private async Task SubtractPlayerAllRechargeAsync(GamePlayerOrderEntity order, int amount)
    {
        var playerId = long.Parse(order.PlayerId, System.Globalization.CultureInfo.InvariantCulture);
        var accountId = long.Parse(order.AccountId, System.Globalization.CultureInfo.InvariantCulture);
        var changed = await _db.Updateable<GamePlayerEntity>()
            .SetColumns(row => row.AllRecharge == (row.AllRecharge ?? 0) - amount)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId && (row.AllRecharge ?? 0) >= amount)
            .ExecuteCommandAsync();
        if (changed == 1)
        {
            return;
        }

        await _db.Updateable<GamePlayerEntity>()
            .SetColumns(row => row.AllRecharge == 0)
            .Where(row => row.Id == playerId && row.UserId == accountId && row.AreaId == order.AreaId && (row.AllRecharge ?? 0) > 0)
            .ExecuteCommandAsync();
    }

    private async Task<GamePlayerOrderEntity> ReadOrderAsync(long orderId)
    {
        return await _db.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == orderId).FirstAsync()
               ?? throw new InvalidOperationException("订单不存在，结算回滚");
    }

    private async Task<GamePlayerOrderFulfillmentEntity?> ReadLedgerAsync(long ledgerId)
    {
        return await _db.Queryable<GamePlayerOrderFulfillmentEntity>().Where(row => row.Id == ledgerId).FirstAsync();
    }

    /// <summary>
    /// 发放请求：类型化发放规格原样带 GrantSpec；渠道交易号与支付时间取订单的已确认渠道流水（前置门已保证采购意图存在；缺失时为空 / 0）。
    /// 报文 ProductId 是前置门由订单商品编号无损转换出的正 long（<see cref="FulfillmentProductId"/>），绝不发 0。
    /// </summary>
    private async Task<GamePlayerOrderSendItemRequest> BuildGrantRequestAsync(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, long playerId, long productId, List<PropertyItemResponse> items)
    {
        var transaction = await _db.Queryable<GamePlayerOrderChannelTransactionEntity>()
            .Where(row => row.OrderId == order.Id && row.Result == ChannelTransactionResult.Confirmed)
            .FirstAsync();
        return new GamePlayerOrderSendItemRequest
        {
            IdempotencyKey = ledger.IdempotencyKey,
            ApplicationId = order.ApplicationId,
            AreaId = order.AreaId,
            OrderId = order.OrderId ?? string.Empty,
            AccountId = order.AccountId ?? string.Empty,
            PlayerId = playerId,
            IsRecharge = true,
            ProductId = productId,
            Items = items,
            GrantDigest = IntentDigest(ledger),
            Amount = order.Amount,
            Channel = order.Channel ?? string.Empty,
            PayChannel = order.PayChannel ?? string.Empty,
            Platform = order.Platform ?? string.Empty,
            IsSandbox = order.IsSandbox == true,
            GrantSpec = order.Content ?? string.Empty,
            PaidAt = transaction?.PaidAt ?? 0,
            TransactionReference = transaction?.ProviderTransactionId ?? string.Empty
        };
    }

    /// <summary>扣除请求：报文 ProductId 与发放请求同源（订单商品编号无损转换出的正 long），发货与退款一致。</summary>
    private static GamePlayerOrderRefundRequest BuildRevokeRequest(GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order, long playerId, long productId, List<PropertyItemResponse> items)
    {
        return new GamePlayerOrderRefundRequest
        {
            IdempotencyKey = ledger.IdempotencyKey,
            ApplicationId = order.ApplicationId,
            AreaId = order.AreaId,
            OrderId = order.OrderId ?? string.Empty,
            AccountId = order.AccountId ?? string.Empty,
            PlayerId = playerId,
            IsRecharge = true,
            ProductId = productId,
            Items = items,
            GrantDigest = IntentDigest(ledger),
            Amount = order.Amount,
            Channel = order.Channel ?? string.Empty,
            PayChannel = order.PayChannel ?? string.Empty,
            Platform = order.Platform ?? string.Empty,
            IsSandbox = order.IsSandbox == true,
            Reason = ledger.FailureReason ?? string.Empty
        };
    }

    /// <summary>意图的道具摘要：账本行道具明细规范 JSON 的 SHA-256，随发放 / 核对请求发往游戏服，回执必须回显同一摘要。</summary>
    private static string IntentDigest(GamePlayerOrderFulfillmentEntity ledger)
    {
        return GamePlayerOrderCanonicalJson.Sha256Hex(ledger.ItemsJson ?? string.Empty);
    }

    private async Task<GamePlayerOrderFulfillmentEntity?> LoadAsync(long ledgerId)
    {
        return await _db.Queryable<GamePlayerOrderFulfillmentEntity>().Where(row => row.Id == ledgerId).FirstAsync();
    }

    private async Task<GamePlayerOrderEntity?> LoadOrderAsync(long orderId)
    {
        return await _db.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == orderId).FirstAsync();
    }

    private long Now()
    {
        return _clock.GetUtcNow().ToUnixTimeSeconds();
    }
}