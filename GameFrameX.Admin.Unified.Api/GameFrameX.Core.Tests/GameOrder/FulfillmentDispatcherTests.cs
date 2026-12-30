using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;
using System.Text.Json;

namespace GameFrameX.Core.Tests.GameOrder;

/// <summary>
/// 统一发货投递器：以假游戏服 + PostgreSQL 库观察账本行状态、订单状态、角色累充与游戏服调用次数。
/// </summary>
public sealed class FulfillmentDispatcherTests : IDisposable
{
    private const long OrderId = 7001;
    private const long RoleId = 20001;
    private const long AccountId = 1;
    private const long AreaId = 10001;

    private readonly IDisposable _dbOwnership;
    private readonly SqlSugarScope _db;
    private readonly MutableTimeProvider _clock = new(1_800_000_000);
    private readonly FakeGameServerHandler _gameServer;
    private readonly FulfillmentIntentService _intents;
    private readonly FulfillmentDispatcher _dispatcher;
    private readonly FulfillmentRefundService _refunds;

    public FulfillmentDispatcherTests()
    {
        (_db, _dbOwnership) = FulfillmentTestDatabase.Create();
        _db.Aop.DataExecuting = SqlSugarAopHelper.HandleBaseAudit;
        _db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameOrderEntity, GameOrderFulfillmentEntity, GameOrderChannelTransactionEntity>();
        _db.CodeFirst.InitTables<GamePaymentConfigVersionEntity>();
        _db.CodeFirst.InitTables<ApplicationEntity>();
        ReadServiceTestAuthorization.Insert(_db, new ApplicationEntity { Id = ReadServiceTestAuthorization.ApplicationId, Name = "fulfillment", Code = "fulfillment", IsEnabled = true });
        _gameServer = new FakeGameServerHandler(_clock);
        _intents = new FulfillmentIntentService(_db, _clock);
        _dispatcher = CreateDispatcher(_gameServer);
        _refunds = new FulfillmentRefundService(_db, _intents, _dispatcher, _clock);
    }

    [Fact]
    public async Task DeliverAsync_LegacyPaidOrder_RecordsConfirmedTransactionAndSettles()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Settled, result.Outcome);
        Assert.True(result.IsSettled);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantCalls);
        var transaction = await _db.Queryable<GameOrderChannelTransactionEntity>().SingleAsync(row => row.OrderId == OrderId);
        Assert.Equal(ChannelTransactionResult.Confirmed, transaction.Result);
        Assert.Equal("txn-7001", transaction.ProviderTransactionId);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Success, ledger.Status);
        Assert.Null(ledger.FailureReason);
        Assert.Equal(FulfillmentKeys.Purchase(ReadServiceTestAuthorization.ApplicationId, "provider-7001"), ledger.IdempotencyKey);
        Assert.False(string.IsNullOrEmpty(ledger.ReceiptId));
        Assert.NotNull(ledger.CommittedAt);
        Assert.Equal(1, ledger.AttemptCount);
        Assert.Equal(0, ledger.OperatorId);
    }

    [Fact]
    public async Task DeliverAsync_ReplayedCallback_GrantsOnlyOnce()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _dispatcher.DeliverAsync(OrderId);

        var replay = await _dispatcher.DeliverAsync(OrderId);
        var byWorker = await _dispatcher.DispatchDueAsync("recovery-worker");

        Assert.True(replay.IsSettled);
        Assert.Equal(0, byWorker);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.QueryCalls);
        Assert.Single(await LedgersAsync());
    }

    [Fact]
    public async Task DeliverAsync_WithoutChannelTransaction_ReviewsWithoutDelivering()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, providerTransactionId: "");

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        Assert.False(result.IsSettled);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, ledger.Status);
        Assert.Equal("payment-unverified", ledger.FailureReason);
        Assert.Equal(0, ledger.AttemptCount);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Theory]
    [InlineData("other-account")]
    [InlineData("other-area")]
    public async Task DeliverAsync_RoleOutsideOrderAccountOrArea_ReviewsTargetInvalid(string mismatch)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId,
            roleUserId: mismatch == "other-account" ? 2 : AccountId,
            orderAreaId: mismatch == "other-area" ? 10002 : AreaId);

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, ledger.Status);
        Assert.Equal("target-invalid", ledger.FailureReason);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task DeliverAsync_TypedGrantSpecWithoutRewards_DeliversEmptyItemsWithGrantSpecAndTransactionFields()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var content = JsonHelper.Serialize(new PlayerCreateOrderResponse
        {
            RoleId = RoleId, ProductId = "30001", Amount = 100, IsNeedPay = true, GrantKind = FulfillmentItems.TypedGrantKind,
            RewardsItem = new List<PropertyItemResponse>(),
        });
        await FulfillmentTestSeed.RewriteContentAsync(_db, OrderId, content, FulfillmentItems.CanonicalDigest(content));

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.True(result.IsSettled);
        Assert.Equal(1, _gameServer.GrantCalls);
        using var body = JsonDocument.Parse(_gameServer.SeenBodies.Last());
        var root = body.RootElement;
        Assert.Empty(root.GetProperty("Items").EnumerateArray());
        Assert.Equal(content, root.GetProperty("GrantSpec").GetString());
        Assert.Equal("txn-7001", root.GetProperty("TransactionReference").GetString());
        Assert.True(root.GetProperty("PaidAt").GetInt64() > 0);
    }

    [Fact]
    public async Task DeliverAsync_EmptyRewardsWithoutTypedKind_ReviewsGrantSpecInvalid()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var content = JsonHelper.Serialize(new PlayerCreateOrderResponse
        {
            RoleId = RoleId, ProductId = "30001", Amount = 100, IsNeedPay = true,
            RewardsItem = new List<PropertyItemResponse>(),
        });
        await FulfillmentTestSeed.RewriteContentAsync(_db, OrderId, content, FulfillmentItems.CanonicalDigest(content));

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, ledger.Status);
        Assert.Equal(FulfillmentReasons.GrantSpecInvalid, ledger.FailureReason);
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task DeliverAsync_SandboxOrder_ShipsWithoutRecharge()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, isSandbox: true);

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.True(result.IsSettled);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task DeliverAsync_AlreadyShippedOrder_VoidsPurchaseRowWithoutDelivering()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, status: OrderStatusEnum.Shipped);

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Voided, result.Outcome);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Voided, ledger.Status);
        Assert.Equal("order-already-shipped", ledger.FailureReason);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task DeliverAsync_PreSendFailure_BacksOffThenReviewsAfterFourthAttempt()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);

        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        var rejected = await _dispatcher.DeliverAsync(OrderId);
        Assert.Equal(FulfillmentOutcome.Rejected, rejected.Outcome);
        var pending = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Pending, pending.Status);
        Assert.Equal(FulfillmentReasons.NotSent, pending.FailureReason);
        Assert.StartsWith("请求未发出：", rejected.Message);
        Assert.Null(pending.ReceiverReceipt);
        Assert.Equal(1, pending.AttemptCount);
        Assert.Equal(_clock.UnixSeconds + 5, pending.NextRetryAt);
        Assert.Equal(_clock.UnixSeconds, pending.FirstAttemptAt);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(FulfillmentOutcome.NotDue, (await _dispatcher.DeliverAsync(OrderId)).Outcome);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));
        Assert.Equal(1, _gameServer.GrantCalls);

        _clock.AdvanceSeconds(5);
        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        Assert.Equal(2, (await PurchaseAsync()).AttemptCount);
        Assert.Equal(_clock.UnixSeconds + 30, (await PurchaseAsync()).NextRetryAt);

        _clock.AdvanceSeconds(30);
        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        Assert.Equal(3, (await PurchaseAsync()).AttemptCount);
        Assert.Equal(_clock.UnixSeconds + 120, (await PurchaseAsync()).NextRetryAt);

        _clock.AdvanceSeconds(120);
        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        var exhausted = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, exhausted.Status);
        Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
        Assert.Equal(4, exhausted.AttemptCount);
        Assert.Null(exhausted.NextRetryAt);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);

        _clock.AdvanceSeconds(10_000);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));
        Assert.Equal(FulfillmentOutcome.Review, (await _dispatcher.DeliverAsync(OrderId)).Outcome);
        Assert.Equal(4, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task RetryManuallyAsync_ResetsExhaustedPurchaseRow_AndDeliversOnce()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.Review, FailureReason = "not-sent-exhausted", NextRetryAt = null, AttemptCount = 4 })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();

        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        var rejected = await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(FulfillmentOutcome.Review, rejected.Outcome);
        var again = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, again.Status);
        Assert.Equal(FulfillmentReasons.NotSentExhausted, again.FailureReason);
        Assert.Equal(5, again.AttemptCount);

        var settled = await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.True(settled.IsSettled);
        var manual = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Success, manual.Status);
        Assert.Null(manual.FailureReason);
        Assert.Equal(ledger.IdempotencyKey, manual.IdempotencyKey);
        Assert.Equal(6, manual.AttemptCount);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
        // 首次投递、人工补发被拒、人工补发成功各一次；投递次数被人工置为 4 后继续累加到 6。
        Assert.Equal(3, _gameServer.GrantCalls);
        Assert.Equal(new[] { ledger.IdempotencyKey }, _gameServer.SeenKeys.Distinct().ToArray());
        Assert.Single(await LedgersAsync());
    }

    [Theory]
    [InlineData("refund-freeze")]
    [InlineData("order-missing")]
    public async Task RetryManuallyAsync_OnRefundFrozenOrMissingOrderRow_DoesNotDeliver(string reason)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, providerTransactionId: "");
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { FailureReason = reason })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();

        var result = await _dispatcher.RetryManuallyAsync(ledger.Id);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        Assert.Equal(FulfillmentStatusEnum.Review, (await PurchaseAsync()).Status);
        Assert.Equal(reason, (await PurchaseAsync()).FailureReason);
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Theory]
    [InlineData("payment-unverified")]
    [InlineData("target-invalid")]
    [InlineData("grant-spec-invalid")]
    [InlineData("grant-spec-unverified")]
    [InlineData("not-sent-exhausted")]
    public async Task RetryManuallyAsync_OnRedeliverableReviewReasons_RetriesOriginalIntentAfterCauseFixed(string reason)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, providerTransactionId: "");
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { FailureReason = reason })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
        // 原因已处理：补齐交易号并按旧渠道口径补记已确认流水，人工补发复位原意图后应照常结算。
        await _db.Updateable<GameOrderEntity>().SetColumns(row => row.ProviderTransactionId == "txn-7001")
            .Where(row => row.Id == OrderId).ExecuteCommandAsync();
        await ChannelTransactionRecorder.EnsureConfirmedForLegacyAsync(_db, await OrderAsync(), 0);

        var result = await _dispatcher.RetryManuallyAsync(ledger.Id);

        Assert.True(result.IsSettled);
        Assert.Equal(FulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
        Assert.Equal(ledger.IdempotencyKey, (await PurchaseAsync()).IdempotencyKey);
        Assert.Equal(1, _gameServer.GrantCalls);
    }

    /// <summary>结果不明的原因（超时未查到回执、回执不符、核对阶段前置门失败）与未登记原因：补发一律拒绝，账本行与发放次数不变。</summary>
    [Theory]
    [InlineData("overdue")]
    [InlineData("receipt-mismatch")]
    [InlineData("outcome-unknown")]
    [InlineData("unregistered-reason")]
    public async Task RetryManuallyAsync_OnUnknownOutcomeReasons_IsRefusedWithoutDelivery(string reason)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, providerTransactionId: "");
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        await _db.Updateable<GameOrderEntity>().SetColumns(row => row.ProviderTransactionId == "txn-7001").Where(row => row.Id == OrderId).ExecuteCommandAsync();
        await ChannelTransactionRecorder.EnsureConfirmedForLegacyAsync(_db, await OrderAsync(), 0);
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { FailureReason = reason, AttemptCount = 1 })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();

        var result = await _dispatcher.RetryManuallyAsync(ledger.Id);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        var current = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Review, current.Status);
        Assert.Equal(reason, current.FailureReason);
        Assert.Null(current.NextRetryAt);
        Assert.Equal(0, _gameServer.GrantCalls);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
    }

    [Fact]
    public async Task CompensateIntent_Dispatched_DoesNotChangeOrderOrRecharge()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _dispatcher.DeliverAsync(OrderId);
        var order = await OrderAsync();

        var first = await _intents.CreateCompensateIntentAsync(order, 42);
        var result = await _dispatcher.DispatchAsync(first.Id, FulfillmentDispatcher.InlineWorker);
        var second = await _intents.CreateCompensateIntentAsync(order, 42);
        await _dispatcher.DispatchAsync(second.Id, FulfillmentDispatcher.InlineWorker);

        Assert.True(result.IsSettled);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
        Assert.Equal(3, _gameServer.GrantCalls);
        var rows = await LedgersAsync();
        Assert.Equal(new[] { FulfillmentTypeEnum.Purchase, FulfillmentTypeEnum.Compensate, FulfillmentTypeEnum.Compensate }, rows.Select(row => row.Type).OrderBy(type => type).ToArray());
        var compensations = rows.Where(row => row.Type == FulfillmentTypeEnum.Compensate).ToList();
        Assert.Equal(2, compensations.Count);
        Assert.All(compensations, row =>
        {
            Assert.Equal(FulfillmentStatusEnum.Success, row.Status);
            Assert.Equal(42, row.OperatorId);
            Assert.Equal(100u, row.Amount);
        });
        Assert.NotEqual(compensations[0].IdempotencyKey, compensations[1].IdempotencyKey);
        Assert.Equal(3, _gameServer.ReceiptCount);
    }

    [Fact]
    public async Task CreateCompensateIntent_WithoutOperator_WritesNothing()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _dispatcher.DeliverAsync(OrderId);

        var error = await Assert.ThrowsAsync<FulfillmentException>(async () => await _intents.CreateCompensateIntentAsync(await OrderAsync(), 0));

        Assert.Equal("operator-required", error.Code);
        Assert.Single(await LedgersAsync());
        Assert.Equal(1, _gameServer.GrantCalls);
    }

    [Theory]
    [InlineData(FulfillmentStatusEnum.InFlight, null, "purchase-in-progress")]
    [InlineData(FulfillmentStatusEnum.AwaitingReceipt, "receipt-unconfirmed", "purchase-in-progress")]
    [InlineData(FulfillmentStatusEnum.Review, "not-sent-exhausted", "purchase-review")]
    public async Task CompensateIntent_WhilePurchaseRowActiveOrExhausted_IsRejected(FulfillmentStatusEnum status, string? reason, string code)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var order = await OrderAsync();
        var purchase = await _intents.EnsurePurchaseIntentAsync(order);
        await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { Status = status, FailureReason = reason! })
            .Where(row => row.Id == purchase.Id).ExecuteCommandAsync();

        var error = await Assert.ThrowsAsync<FulfillmentException>(async () => await _intents.CreateCompensateIntentAsync(await OrderAsync(), 42));

        Assert.Equal(code, error.Code);
        Assert.Single(await LedgersAsync());
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task Refund_UndeliveredOrder_VoidsRefundRowAndOrderWithoutCallingGameServer()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _intents.EnsurePurchaseIntentAsync(await OrderAsync());

        var result = await _refunds.RecordChannelRefundAsync(OrderId, "test");

        Assert.Equal(FulfillmentOutcome.Voided, result.Outcome);
        Assert.True(result.IsSettled);
        Assert.Equal(OrderStatusEnum.Voided, (await OrderAsync()).Status);
        var refund = await RefundAsync();
        Assert.Equal(FulfillmentStatusEnum.Voided, refund.Status);
        Assert.Equal(FulfillmentStatusEnum.Voided, (await PurchaseAsync()).Status);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
        Assert.Equal(0, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.RevokeCalls);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));
    }

    [Fact]
    public async Task Refund_DeliveredLegacyOrder_RevokesOnceAndClawsBackRecharge()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _dispatcher.DeliverAsync(OrderId);

        var result = await _refunds.RecordChannelRefundAsync(OrderId, "test");
        var replay = await _refunds.RecordChannelRefundAsync(OrderId, "test");

        Assert.True(result.IsSettled);
        Assert.True(replay.IsSettled);
        Assert.Equal(OrderStatusEnum.Refunded, (await OrderAsync()).Status);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(1, _gameServer.RevokeCalls);
        var refund = await RefundAsync();
        Assert.Equal(FulfillmentStatusEnum.Success, refund.Status);
        Assert.Null(refund.FailureReason);
        Assert.Equal(FulfillmentKeys.Refund(ReadServiceTestAuthorization.ApplicationId, "provider-7001"), refund.IdempotencyKey);
        Assert.Equal(FulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
    }

    [Fact]
    public async Task Refund_DeliveredDirectOrder_RecordsWithoutClawbackOrGameServerCall()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, isDirect: true);
        await FulfillmentTestSeed.SeedConfirmedTransactionAsync(_db, OrderId);
        var delivered = await _dispatcher.DeliverAsync(OrderId);
        Assert.True(delivered.IsSettled);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);

        var result = await _refunds.RecordChannelRefundAsync(OrderId, "test");

        Assert.True(result.IsSettled);
        Assert.Equal(OrderStatusEnum.Refunded, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.RevokeCalls);
        var refund = await RefundAsync();
        Assert.Equal(FulfillmentStatusEnum.Voided, refund.Status);
        Assert.Equal(FulfillmentRefundService.RecordedWithoutClawback, refund.FailureReason);
    }

    [Fact]
    public async Task RequestAsync_FreezesPendingPurchaseRow()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, isDirect: true);
        await FulfillmentTestSeed.SeedConfirmedTransactionAsync(_db, OrderId);
        var order = await OrderAsync();
        var purchase = await _intents.EnsurePurchaseIntentAsync(order);

        var refund = await _refunds.RequestAsync(order, "chargeback", 7);
        var deliver = await _dispatcher.DeliverAsync(OrderId);
        var due = await _dispatcher.DispatchDueAsync("worker");

        Assert.Equal(FulfillmentTypeEnum.Refund, refund.Type);
        Assert.Equal(FulfillmentStatusEnum.Pending, refund.Status);
        Assert.Equal("chargeback", refund.FailureReason);
        Assert.Equal(7, refund.OperatorId);
        var frozen = await _db.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Id == purchase.Id);
        Assert.Equal(FulfillmentStatusEnum.Review, frozen.Status);
        Assert.Equal("refund-freeze", frozen.FailureReason);
        Assert.Null(frozen.NextRetryAt);
        Assert.Equal(OrderStatusEnum.InitiateRefund, (await OrderAsync()).Status);
        Assert.Equal(FulfillmentOutcome.Review, deliver.Outcome);
        Assert.Equal(0, due);
        Assert.Equal(0, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.RevokeCalls);
        Assert.Equal(0, (await RoleAsync()).AllRecharge);
    }

    [Fact]
    public async Task UnknownGrant_LostAck_OnlyQueriesReceiptAndNeverRedelivers()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);

        _gameServer.DropNextAckAfterPersist = true;
        var unknown = await _dispatcher.DeliverAsync(OrderId);
        var awaiting = await PurchaseAsync();
        Assert.Equal(FulfillmentOutcome.Retry, unknown.Outcome);
        Assert.False(unknown.IsSettled);
        Assert.Equal(FulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
        Assert.Equal("receipt-unconfirmed", awaiting.FailureReason);
        Assert.Equal(OrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));

        _clock.AdvanceSeconds(5);
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        // 核对结算后同一行不再到期。
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));

        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(1, _gameServer.QueryCalls);
        var settled = await PurchaseAsync();
        Assert.Equal(FulfillmentStatusEnum.Success, settled.Status);
        Assert.Equal(1, settled.AttemptCount);
        Assert.Equal(OrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await RoleAsync()).AllRecharge);
    }

    [Theory]
    [InlineData(OrderStatusEnum.Unpaid, 100, OrderStatusEnum.Voided)]
    [InlineData(OrderStatusEnum.Unpaid, 101, OrderStatusEnum.Unpaid)]
    [InlineData(OrderStatusEnum.NotShipped, 99, OrderStatusEnum.NotShipped)]
    [InlineData(OrderStatusEnum.Shipped, 99, OrderStatusEnum.Shipped)]
    public async Task Expiry_ClosesOnlyUnpaidAtOwnDeadline(OrderStatusEnum initial, long expires, OrderStatusEnum expected)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, status: initial);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity { PaymentConfigVersionId = 42, ExpiresAt = expires }).Where(o => o.Id == OrderId).ExecuteCommandAsync();
        var expiry = new LegacyPaymentExpiry(_db, new ClientApiTestHttpClientFactory(_gameServer), _dispatcher);

        await expiry.RunAsync(100, default);
        await expiry.RunAsync(100, default);

        Assert.Equal(expected, (await OrderAsync()).Status);
        Assert.Empty(await LedgersAsync());
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    [Theory]
    [InlineData("EUR", false)]
    [InlineData("CNY", true)]
    public async Task RoundFour_XsollaExpiryChecksCurrencyAndRecordsTrade(string currency, bool confirmed)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId, status: OrderStatusEnum.Unpaid, providerTransactionId: "901");
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
        {
            PayChannel = "xsolla", PaymentConfigVersionId = 42, ExpiresAt = 100, EffectivePackageId = 6001, SourcePackageId = 6001,
        }).Where(o => o.Id == OrderId).ExecuteCommandAsync();
        await _db.Insertable(new GamePaymentConfigVersionEntity
        {
            Id = 42, ApplicationId = ReadServiceTestAuthorization.ApplicationId, PackageId = 6001, PayChannel = "xsolla",
            ConfigJson = "{}", MerchantFingerprint = GameFrameX.Core.Service.Business.PaymentVersions.Fingerprint("xsolla", "{}"),
        }).ExecuteCommandAsync();
        _gameServer.TransactionQueryJson = JsonHelper.Serialize(new { transactions = new[] { new
        {
            transaction_id = 901, external_id = "7001", status = "done", user = new { id = "20001" },
            amount = new { amount = 1, currency }, purchase = new { items = new[] { new { sku = "30001", quantity = 1 } } },
        } } });
        await new LegacyPaymentExpiry(_db, new ClientApiTestHttpClientFactory(_gameServer), _dispatcher).RunAsync(100, default);
        Assert.Equal(confirmed ? OrderStatusEnum.Shipped : OrderStatusEnum.Unpaid, (await OrderAsync()).Status);
        Assert.Equal(confirmed ? 1 : 0, _gameServer.GrantCalls);
        Assert.Equal(confirmed ? 1 : 0, (await LedgersAsync()).Count);
        Assert.Equal(confirmed ? 1 : 0, await _db.Queryable<GameOrderChannelTransactionEntity>().CountAsync());
    }

    private FulfillmentDispatcher CreateDispatcher(FakeGameServerHandler gameServer)
    {
        return new FulfillmentDispatcher(_db, new FulfillmentClient(new ClientApiTestHttpClientFactory(gameServer), FulfillmentTestOptions.Signed), new FulfillmentOptions(), _clock, _intents);
    }

    private Task<GameOrderEntity> OrderAsync() => _db.Queryable<GameOrderEntity>().SingleAsync(row => row.Id == OrderId);

    private Task<GameRoleEntity> RoleAsync() => _db.Queryable<GameRoleEntity>().SingleAsync(row => row.Id == RoleId);

    private Task<GameOrderFulfillmentEntity> PurchaseAsync() => _intents.FindPurchaseAsync(ReadServiceTestAuthorization.ApplicationId, OrderId)!;

    private Task<GameOrderFulfillmentEntity> RefundAsync() => _intents.FindRefundAsync(ReadServiceTestAuthorization.ApplicationId, OrderId)!;

    private Task<List<GameOrderFulfillmentEntity>> LedgersAsync() => _db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.OrderId == OrderId).ToListAsync();

    public void Dispose()
    {
        _db.Dispose();
        _dbOwnership.Dispose();
    }
}

/// <summary>旧渠道订单的最小种子：区服、角色与奖励快照订单，审计列显式写入以便在独占 PostgreSQL 实例中复现。</summary>
internal static class FulfillmentTestSeed
{
    public const string GameServerAddress = "https://game-server.test";

    public static async Task SeedAsync(ISqlSugarClient db, long orderId, OrderStatusEnum status = OrderStatusEnum.NotShipped, long roleId = 20001,
        long roleUserId = 1, string orderAccountId = "1", long areaId = 10001, string providerTransactionId = "txn-7001",
        bool isSandbox = false, bool isDirect = false, long? orderAreaId = null)
    {
        var applicationId = ReadServiceTestAuthorization.ApplicationId;
        var now = DateTimeOffset.UnixEpoch.ToUnixTimeSeconds() + 1_800_000_000;
        await db.Insertable(new GameAreaEntity
        {
            ApplicationId = applicationId, Id = areaId, CreatedId = 1, CreatedTime = now, CreatedName = "test", UpdateCount = 0, UpdateTime = now,
            UpdatedId = 1, UpdatedName = "test", IsDeleted = false, IsEnabled = true, DeleteTime = 0, DeletedId = 0, DeletedName = string.Empty, RowVersion = 0,
            Name = "test-area", Description = "test-area", HttpManageUrl = GameServerAddress, TcpSocketUrl = "tcp://game-server.test", WebSocketUrl = "wss://game-server.test",
            CurrentLoad = 0, CreationTime = now, LastMaintenanceTime = now, ServerVersion = "test", ServerType = "test", LocalizationKey = "test", AllowedPlayerProfile = "test",
            ServerEvents = "test", AccessControls = "test", ServerContainerId = "test", ServerParams = "test", AppVersion = "test",
        }).ExecuteCommandAsync();

        await db.Insertable(new GameRoleEntity
        {
            Id = roleId, CreatedId = 1, CreatedTime = now, CreatedName = "test", UpdateCount = 0, UpdateTime = now, UpdatedId = 1, UpdatedName = "test",
            IsDeleted = false, IsEnabled = true, DeleteTime = 0, DeletedId = 0, DeletedName = string.Empty, RowVersion = 0, Name = "test-role", Description = "test-role",
            UserId = roleUserId, AreaId = areaId, Level = 1, IsSandbox = false, LastLoginTime = now, State = 0, Avatar = 0, CurrentExp = 0, CurrentLevelConfigId = 0,
            Gender = false, AvatarFrame = 0, AllRecharge = 0, OnlineTime = 0,
        }).ExecuteCommandAsync();

        var content = JsonHelper.Serialize(new PlayerCreateOrderResponse
        {
            RoleId = roleId, ProductId = "30001", Amount = 100, IsNeedPay = true,
            RewardsItem = new List<PropertyItemResponse> { new() { Id = 1, ItemId = 1, Count = 10, } },
        });
        await db.Insertable(new GameOrderEntity
        {
            ApplicationId = applicationId, Id = orderId, CreatedId = 1, CreatedTime = now, CreatedName = "test", UpdateCount = 0, UpdateTime = now,
            UpdatedId = 1, UpdatedName = "test", IsDeleted = false, IsEnabled = true, DeleteTime = 0, DeletedId = 0, DeletedName = string.Empty, RowVersion = 0,
            AreaId = orderAreaId ?? areaId, PlayerId = roleId.ToString(), Status = status, Amount = 100, ProductId = "30001", OrderId = $"provider-{orderId}", AccountId = orderAccountId,
            Channel = "channel", PayChannel = "google", Platform = "android", IsSandbox = isSandbox, IsDirectPurchase = isDirect, AdventureSuffix = string.Empty,
            RoleRegisterTime = now, AppleTransactionId = string.Empty, AppleOriginalTransactionId = string.Empty, AppleReceiptEnvironment = string.Empty, AppleVerifiedTime = now,
            ProviderTransactionId = providerTransactionId, PaidAt = now, Currency = "CNY",
            Content = content,
            GrantDigest = FulfillmentItems.CanonicalDigest(content),
        }).ExecuteCommandAsync();
    }

    /// <summary>改写订单快照：内容与摘要分别指定（摘要缺省置空），用于模拟旧快照或摘要不一致。</summary>
    public static async Task RewriteContentAsync(ISqlSugarClient db, long orderId, string content, string grantDigest = "")
    {
        await db.Updateable<GameOrderEntity>().SetColumns(row => new GameOrderEntity { Content = content, GrantDigest = grantDigest })
            .Where(row => row.Id == orderId).ExecuteCommandAsync();
    }

    /// <summary>已验证奖励快照原文（与 <see cref="SeedAsync"/> 缺省角色一致），配合 <see cref="RewriteContentAsync"/> 把订单改回可发放内容。</summary>
    public static string Content { get; } = JsonHelper.Serialize(new PlayerCreateOrderResponse
    {
        RoleId = 20001, ProductId = "30001", Amount = 100, IsNeedPay = true,
        RewardsItem = new List<PropertyItemResponse> { new() { Id = 1, ItemId = 1, Count = 10, } },
    });

    /// <summary>直连订单的已确认渠道流水（正常由支付确认事务写入）。</summary>
    public static async Task SeedConfirmedTransactionAsync(ISqlSugarClient db, long orderId)
    {
        var order = await db.Queryable<GameOrderEntity>().SingleAsync(row => row.Id == orderId);
        await db.Insertable(new GameOrderChannelTransactionEntity
        {
            ApplicationId = order.ApplicationId, Environment = order.Environment, Channel = order.PayChannel, MerchantScope = order.MerchantScope,
            ProviderTransactionId = order.ProviderTransactionId, OutTradeNo = order.OrderId, AmountMinor = order.Amount, Currency = order.Currency ?? string.Empty,
            PaidAt = order.PaidAt ?? 0, Result = ChannelTransactionResult.Confirmed, OrderId = order.Id,
        }).ExecuteCommandAsync();
    }
}
