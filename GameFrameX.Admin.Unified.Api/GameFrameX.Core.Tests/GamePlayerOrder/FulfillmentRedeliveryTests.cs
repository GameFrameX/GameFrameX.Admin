using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using SqlSugar;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

/// <summary>
/// 「结果不明禁止再投」（2026-12-28 返修）：在真实游戏服无按键幂等、无回执查询的现状下，丢回执的订单经 overdue 再补发会双发。
/// 这里以内购旧渠道订单（<see cref="FulfillmentTestSeed"/>）在假游戏服的「按键去重」与「无去重」两种模式下验证：
/// 结果不明的行只核对不重投，可重投的只有发送前失败耗尽与投递前置门失败；并发补发至多一次投递；迟到回执恰好结算一次。
/// 网页商城一侧见 <see cref="WebShopFulfillmentTests"/>，HTTP 层的稳定错误码见 OwnerOpsParentMutationTests。
/// </summary>
public sealed class FulfillmentRedeliveryTests : IDisposable
{
    private const long OrderId = 7101;
    private const long PlayerId = 20001;

    private readonly IDisposable _dbOwnership;
    private readonly SqlSugarScope _db;
    private readonly MutableTimeProvider _clock = new(1_800_000_000);
    private readonly FakeGameServerHandler _gameServer;
    private readonly GamePlayerOrderFulfillmentIntentService _intents;
    private readonly GamePlayerOrderFulfillmentDispatcher _dispatcher;

    public FulfillmentRedeliveryTests()
    {
        (_db, _dbOwnership) = FulfillmentTestDatabase.Create();
        _db.Aop.DataExecuting = SqlSugarAopHelper.HandleBaseAudit;
        _db.CodeFirst.InitTables<GameAreaEntity, GamePlayerEntity, GamePlayerOrderEntity, GamePlayerOrderFulfillmentEntity, GamePlayerOrderChannelTransactionEntity>();
        _db.CodeFirst.InitTables<GamePaymentConfigVersionEntity>();
        _db.CodeFirst.InitTables<ApplicationEntity>();
        ReadServiceTestAuthorization.Insert(_db, new ApplicationEntity { Id = ReadServiceTestAuthorization.ApplicationId, Name = "redelivery", Code = "redelivery", IsEnabled = true });
        _gameServer = new FakeGameServerHandler(_clock);
        _intents = new GamePlayerOrderFulfillmentIntentService(_db, _clock);
        _dispatcher = new GamePlayerOrderFulfillmentDispatcher(_db, new FulfillmentClient(new ClientApiTestHttpClientFactory(_gameServer), FulfillmentTestOptions.Signed),
            new FulfillmentOptions { RetrySeconds = new[] { 5, 30, 120 }, ReviewAfterSeconds = 600, LeaseSeconds = 60 }, _clock, _intents);
    }

    [Fact]
    public async Task RoundSix_MissingSigningConfigurationRetriesOnlyWithUnsentHistory()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var unsigned = new GamePlayerOrderFulfillmentDispatcher(_db, new FulfillmentClient(new ClientApiTestHttpClientFactory(_gameServer),
            new FulfillmentOptions()), new FulfillmentOptions(), _clock, _intents);
        await unsigned.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        Assert.Equal(FulfillmentReasons.NotSent, ledger.FailureReason);
        Assert.Equal(0, _gameServer.GrantCalls);
        _clock.AdvanceSeconds(5);
        await _dispatcher.DispatchDueAsync("configured");
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
    }

    [Theory]
    [InlineData("not-sent")]
    [InlineData("not-sent-exhausted")]
    [InlineData("retry-exhausted")]
    public async Task RoundSix_OldUnknownHistoryOverridesLaterFailures(string reason)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var ledger = await _intents.EnsurePurchaseIntentAsync(await OrderAsync());
        var status = reason == FulfillmentReasons.NotSent ? GamePlayerOrderFulfillmentStatusEnum.Pending : GamePlayerOrderFulfillmentStatusEnum.Review;
        var now = _clock.UnixSeconds;
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity
            {
                Status = status, FailureReason = reason, NextRetryAt = now, AttemptCount = 2,
                ConsumedNegativeReceipts = "{\"prior\":\"1:legacy:1800000000\"}"
            }).Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
        await _dispatcher.DispatchDueAsync("restarted");
        await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(await PurchaseAsync()));
        Assert.Equal(0, _gameServer.GrantCalls);
    }

    public static IEnumerable<object[]> RecoveryCases()
    {
        foreach (var shop in new[] { false, true })
        foreach (var manual in new[] { false, true })
        foreach (var deduplicate in new[] { false, true })
        foreach (var scenario in new[] { "future", "late", "credited", "legacy", "missing", "empty", "error", "business", "dns", "connection" })
        {
            yield return new object[] { shop, manual, deduplicate, scenario };
        }
    }

    [Theory]
    [MemberData(nameof(RecoveryCases))]
    public async Task RoundSix_RecoveryMatrix(bool shop, bool manual, bool deduplicate, string scenario)
    {
        using (var storefront = shop ? await WebShopFulfillmentTests.Fixture.CreateAsync(deduplicate) : null)
        {
            var database = storefront?.Db.MainDb ?? _db;
            var server = storefront?.GameServer ?? _gameServer;
            var clock = storefront?.Clock ?? _clock;
            var dispatcher = storefront?.Dispatcher ?? _dispatcher;
            server.DeduplicateByKey = deduplicate;
            switch (scenario)
            {
                case "credited":
                case "future":
                    server.DropNextAckAfterPersist = true;
                    break;
                case "business":
                    server.NextBusinessCode = 4101;
                    break;
                case "dns":
                    server.BeforeSendFailure = HttpRequestError.NameResolutionError;
                    break;
                case "connection":
                    server.BeforeSendFailure = HttpRequestError.ConnectionError;
                    break;
                default:
                    server.FailNext();
                    break;
            }

            if (storefront != null)
            {
                var order = await WebShopTestContext.SeedUnpaidOrderAsync(storefront.Db);
                await storefront.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(order.OrderId));
            }
            else
            {
                await FulfillmentTestSeed.SeedAsync(_db, OrderId);
                await dispatcher.DeliverAsync(OrderId);
            }

            var ledger = await database.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync();
            if (scenario == "credited")
            {
                server.ClearReceipts();
            }

            if (scenario == "legacy")
            {
                var history = JsonHelper.Serialize(new Dictionary<string, string> { ["old"] = $"1:{ledger.LastAttemptLease}:1800000001" });
                await database.Updateable<GamePlayerOrderFulfillmentEntity>()
                    .SetColumns(row => new GamePlayerOrderFulfillmentEntity
                    {
                        Status = GamePlayerOrderFulfillmentStatusEnum.Pending, FailureReason = "rejected", NextRetryAt = 1800000001,
                        ConsumedNegativeReceipts = history
                    }).Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
            }

            clock.AdvanceSeconds(5);
            var unsent = scenario is "dns" or "connection";
            if (unsent)
            {
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, ledger.Status);
                Assert.Equal(1800000005, ledger.NextRetryAt);
                if (manual)
                {
                    await dispatcher.DispatchAsync(ledger.Id, "operator");
                }
                else
                {
                    await dispatcher.DispatchDueAsync("worker");
                }
            }
            else
            {
                if (scenario == "missing")
                {
                    server.NextNotFinal = true;
                }
                else if (scenario == "error")
                {
                    server.NextQueryBusinessCode = true;
                }
                else if (scenario != "business")
                {
                    server.NextNotGrantedFinal = true;
                    server.NegativeReceiptId = "review";
                    server.NegativeCommittedAt = clock.UnixSeconds + (scenario == "future" ? 1 : 0);
                    if (scenario == "empty")
                    {
                        server.InvalidNegativeReceiptField = "receiptId";
                    }
                }

                if (manual)
                {
                    await dispatcher.ReconcileAsync(ledger.Id, "operator");
                }
                else
                {
                    await dispatcher.DispatchDueAsync("worker");
                }

                if (scenario == "future")
                {
                    await dispatcher.RetryManuallyAsync(ledger.Id);
                    Assert.Equal(1, server.GrantCalls);
                    clock.AdvanceSeconds(1);
                    server.NextNotGrantedFinal = true;
                    using (var fresh = database.CopyNew())
                    {
                        var restarted = new GamePlayerOrderFulfillmentDispatcher(fresh, new FulfillmentClient(new ClientApiTestHttpClientFactory(server), FulfillmentTestOptions.Signed),
                            new FulfillmentOptions(), clock, new GamePlayerOrderFulfillmentIntentService(fresh, clock));
                        await restarted.ReconcileAsync(ledger.Id, "restart");
                    }

                    await dispatcher.RetryManuallyAsync(ledger.Id);
                    Assert.Equal(1, server.GrantCalls);
                    server.RepeatDenial = true;
                    await Task.WhenAll(FulfillmentTestDatabase.SeparateRequestAsync(() => dispatcher.ReconcileAsync(ledger.Id, "first")),
                        FulfillmentTestDatabase.SeparateRequestAsync(() => dispatcher.ReconcileAsync(ledger.Id, "second")));
                }

                server.RepeatDenial = false;
                if (scenario is not ("future" or "credited"))
                {
                    server.CompleteDelayedGrant(ledger.IdempotencyKey);
                }

                if (scenario == "credited")
                {
                    server.PersistReceipt(ledger.IdempotencyKey);
                }

                clock.AdvanceSeconds(121);
                await dispatcher.RetryManuallyAsync(ledger.Id);
                await dispatcher.DispatchDueAsync("recovery");
            }

            Assert.Equal((unsent ? 2 : 1, 1), (server.GrantCalls, server.GrantsDelivered));
            await dispatcher.ReconcileAsync(ledger.Id, "positive");
            await dispatcher.ReconcileAsync(ledger.Id, "repeat");
            Assert.Equal(ledger.IdempotencyKey, Assert.Single(server.SeenKeys.Distinct()));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await database.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync()).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await database.Queryable<GamePlayerOrderEntity>().SingleAsync()).Status);
            Assert.Equal(shop ? 650 : 100, (await (storefront?.PlayerAsync() ?? PlayerAsync())).AllRecharge);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task RoundFive_SameSecondDecisionsCannotAuthorizeDelivery(bool manual, bool deduplicate)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DeduplicateByKey = deduplicate;
        _gameServer.FailNext();
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        foreach (var identifier in new[] { "first", "second" })
        {
            _gameServer.NextNotGrantedFinal = true;
            _gameServer.NegativeReceiptId = identifier;
            _gameServer.DropNextAckAfterPersist = identifier == "first";
            if (manual)
            {
                await _dispatcher.ReconcileAsync(ledger.Id, "operator");
                await _dispatcher.RetryManuallyAsync(ledger.Id);
            }
            else
            {
                await DispatchImmediatelyAsync(ledger.Id);
                await DispatchImmediatelyAsync(ledger.Id);
            }
        }

        Assert.Equal((1, 0), (_gameServer.GrantCalls, _gameServer.GrantsDelivered));
        Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await PurchaseAsync()).FailureReason);
    }

    // 固定时钟下模拟到期，不改写投递开始、完成时间或租约。
    private async Task DispatchImmediatelyAsync(long ledgerId)
    {
        var now = _clock.UnixSeconds;
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { NextRetryAt = now })
            .Where(row => row.Id == ledgerId && row.NextRetryAt != null).ExecuteCommandAsync();
        await _dispatcher.DispatchDueAsync("recovery");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task RoundFive_LaterDenialThenSameSecondReplay(bool manual, bool deduplicate)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DeduplicateByKey = deduplicate;
        _gameServer.DropNextAckAfterPersist = true;
        _gameServer.AfterGrant = () =>
        {
            _clock.AdvanceSeconds(3);
            return Task.CompletedTask;
        };
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        Assert.Equal(ledger.LastAttemptAt + 3, ledger.LastAttemptCompletedAt);
        _clock.AdvanceSeconds(5);
        foreach (var timestamp in new[] { _clock.UnixSeconds, ledger.LastAttemptCompletedAt, ledger.LastAttemptAt + 1 })
        {
            _gameServer.NextNotGrantedFinal = true;
            _gameServer.NegativeReceiptId = $"other-{timestamp}";
            _gameServer.NegativeCommittedAt = timestamp;
            if (manual || (await PurchaseAsync()).Status == GamePlayerOrderFulfillmentStatusEnum.Review)
            {
                await _dispatcher.ReconcileAsync(ledger.Id, "operator");
            }

            await _dispatcher.DispatchDueAsync("worker");
            await _dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal((1, 1), (_gameServer.GrantCalls, _gameServer.GrantsDelivered));
            Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await PurchaseAsync()).FailureReason);
        }
    }

    [Fact]
    public async Task RoundFive_ConcurrentUnsentRetriesUntilReview()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        await _intents.EnsurePurchaseIntentAsync(await OrderAsync());
        var options = new FulfillmentOptions();
        for (var attempt = 1; attempt <= options.MaxAttempts; attempt++)
        {
            _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            await Task.WhenAll(FulfillmentTestDatabase.SeparateRequestAsync(() => _dispatcher.DispatchDueAsync("first")),
                FulfillmentTestDatabase.SeparateRequestAsync(() => _dispatcher.DispatchDueAsync("second")));
            Assert.Equal(attempt, (await PurchaseAsync()).AttemptCount);
            Assert.Equal(attempt, _gameServer.GrantCalls);
            _clock.AdvanceSeconds(options.BackoffFor(attempt));
        }

        Assert.Equal(0, await _dispatcher.DispatchDueAsync("exhausted"));
        var exhausted = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, exhausted.Status);
        Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
    }

    [Fact]
    public async Task RoundFive_FullHistoryNeverEvictsAnOldDecision()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.FailNext();
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        var history = JsonHelper.Serialize(Enumerable.Range(1, 64).ToDictionary(index => $"old-{index}", index => $"{index}:other:1"));
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { ConsumedNegativeReceipts = history })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
        _clock.AdvanceSeconds(1);
        _gameServer.NextNotGrantedFinal = true;
        await _dispatcher.ReconcileAsync(ledger.Id, "full");
        await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(history, (await PurchaseAsync()).ConsumedNegativeReceipts);
        Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await PurchaseAsync()).FailureReason);
        Assert.Equal(1, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task RoundFive_ExpiredLeaseWithoutCompletionCannotAuthorizeRetry()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;
        _gameServer.AfterGrant = () =>
        {
            _clock.AdvanceSeconds(61);
            return Task.CompletedTask;
        };
        await _intents.EnsurePurchaseIntentAsync(await OrderAsync());
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("original"));
        var ledger = await PurchaseAsync();
        Assert.Equal(0, ledger.LastAttemptCompletedAt);
        _gameServer.NextNotGrantedFinal = true;
        await _dispatcher.DispatchDueAsync("replacement");
        await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await PurchaseAsync()).FailureReason);
        Assert.Equal(1, _gameServer.GrantCalls);
    }

    [Fact]
    public async Task SameSecondGrantDenial_RequiresLaterConfirmation()
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DenyNextGrant = true;
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
        Assert.Null(ledger.ConsumedNegativeReceipts);
        _clock.AdvanceSeconds(1);
        _gameServer.NextNotGrantedFinal = true;
        await _dispatcher.ReconcileAsync(ledger.Id, "later");
        Assert.Null((await PurchaseAsync()).ConsumedNegativeReceipts);
        await _dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.GrantsDelivered);
        Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await PurchaseAsync()).FailureReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyFinalNegativeReceipt_NeverUnlocksRedelivery(bool deduplicate)
    {
        _gameServer.DeduplicateByKey = deduplicate;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var server = _gameServer;
        var dispatcher = _dispatcher;
        server.FailNext();
        await dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        Assert.Equal(0, server.GrantsDelivered);
        server.NextQueryBusinessCode = true;
        await dispatcher.ReconcileAsync(ledger.Id, "operator");
        await dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(1, server.GrantCalls);
        foreach (var field in new[] { "granted", "final", "orderId", "idempotencyKey", "grantDigest", "committedAt", "receiptId" })
        {
            server.NextNotGrantedFinal = true;
            server.OmitAckField = field;
            await dispatcher.ReconcileAsync(ledger.Id, "operator");
            await dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(1, server.GrantCalls);
        }

        foreach (var field in new[] { "receiptId", "committedAt" })
        {
            server.NextNotGrantedFinal = true;
            server.InvalidNegativeReceiptField = field;
            await dispatcher.ReconcileAsync(ledger.Id, "operator");
            await dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(1, server.GrantCalls);
        }

        server.NextNotGrantedFinal = true;
        server.TamperNextAckGrantDigest = "different";
        await dispatcher.ReconcileAsync(ledger.Id, "operator");
        await dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(1, server.GrantCalls);
        server.NegativeCommittedAt = _clock.UnixSeconds - 1;
        server.NextNotGrantedFinal = true;
        await dispatcher.ReconcileAsync(ledger.Id, "stale");
        await dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(1, server.GrantCalls);
        _clock.AdvanceSeconds(1);
        server.NegativeCommittedAt = null;
        server.NextNotGrantedFinal = true;
        await Task.WhenAll(FulfillmentTestDatabase.SeparateRequestAsync(() => dispatcher.ReconcileAsync(ledger.Id, "first")),
            FulfillmentTestDatabase.SeparateRequestAsync(() => dispatcher.ReconcileAsync(ledger.Id, "second")));
        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            FulfillmentTestDatabase.SeparateRequestAsync(() => dispatcher.RetryManuallyAsync(ledger.Id))));
        Assert.Equal(1, server.GrantCalls);
        Assert.Equal(0, server.GrantsDelivered);
        server.CompleteDelayedGrant(ledger.IdempotencyKey);
        await dispatcher.ReconcileAsync(ledger.Id, "late");
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryBusinessFailure_NeverUnlocksDelivery(bool deduplicate)
    {
        _gameServer.DeduplicateByKey = deduplicate;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;
        await _dispatcher.DeliverAsync(OrderId);
        var ledger = await PurchaseAsync();
        for (var iteration = 0; iteration < 3; iteration++)
        {
            _gameServer.NextQueryBusinessCode = true;
            await _dispatcher.ReconcileAsync(ledger.Id, "operator");
            await _dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await PurchaseAsync()).Status);
            Assert.Equal(1, _gameServer.GrantCalls);
        }

        Assert.Equal(3, _gameServer.QueryCalls);
    }

    /// <summary>a. 首投已发放但丢回执：只核对不重投，核对查到回执后结算一次；两种替身模式都恰一发放、恰一累充。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostAck_OnlyReconciles_AndSettlesOnce_WithSingleGrant(bool dedup)
    {
        _gameServer.DeduplicateByKey = dedup;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;

        var delivered = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Retry, delivered.Outcome);
        var awaiting = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
        Assert.Equal(FulfillmentReasons.ReceiptUnconfirmed, awaiting.FailureReason);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(awaiting));

        // 结果不明：重发被拒，只有核对可用；多轮后台接管只查询，发放次数不变。
        var refused = await _dispatcher.RetryManuallyAsync(awaiting.Id);
        Assert.Equal(FulfillmentOutcome.Review, refused.Outcome);
        Assert.Contains("只能核对", refused.Message, StringComparison.Ordinal);
        _clock.AdvanceSeconds(5);
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        _clock.AdvanceSeconds(30);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));

        var settled = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, settled.Status);
        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await PlayerAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.True(_gameServer.QueryCalls >= 1);
        // 结算后再重发 / 再核对都幂等回放，不再发放。
        Assert.Equal(FulfillmentOutcome.Settled, (await _dispatcher.RetryManuallyAsync(settled.Id)).Outcome);
        Assert.Equal(FulfillmentOutcome.Settled, (await _dispatcher.ReconcileAsync(settled.Id, "operator")).Outcome);
        Assert.Equal(1, _gameServer.GrantsDelivered);
    }

    /// <summary>
    /// b. 持续丢回执（核对也查不到）：多轮核对仍恰一发放；超时转 overdue 后重发被拒；迟到回执出现后经核对恰好结算一次、不重复累充。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PersistentAckLoss_NeverRedelivers_LateReceiptSettlesOnce(bool dedup)
    {
        _gameServer.DeduplicateByKey = dedup;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;
        await _dispatcher.DeliverAsync(OrderId);
        // 核对阶段每轮都查无记录（回执未终局），后台接管只查询、不重投。
        foreach (var backoff in new long[] { 5, 30, 120 })
        {
            _clock.AdvanceSeconds(backoff);
            _gameServer.NextNotFinal = true;
            Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await PurchaseAsync()).Status);
        }

        // 超过核对时限仍未查到回执：转 overdue（只核对），重发入口一律拒绝，发放次数不变。
        _clock.AdvanceSeconds(601);
        _gameServer.NextNotFinal = true;
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        var overdue = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, overdue.Status);
        Assert.Equal(FulfillmentReasons.Overdue, overdue.FailureReason);
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(overdue));
        var refused = await _dispatcher.RetryManuallyAsync(overdue.Id);
        Assert.Equal(FulfillmentOutcome.Review, refused.Outcome);
        Assert.Equal(1, overdue.AttemptCount);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await OrderAsync()).Status);
        Assert.Equal(0, (await PlayerAsync()).AllRecharge);

        // 迟到回执：人工核对（只查回执）时游戏服才返回已发放 → 结算一次，不重复累充；再次核对幂等。
        var reconciled = await _dispatcher.ReconcileAsync(overdue.Id, "operator");
        Assert.Equal(FulfillmentOutcome.Settled, reconciled.Outcome);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await PlayerAsync()).AllRecharge);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(FulfillmentOutcome.Settled, (await _dispatcher.ReconcileAsync(overdue.Id, "operator")).Outcome);
        Assert.Equal(100, (await PlayerAsync()).AllRecharge);
    }

    /// <summary>c. 人工核对不改变可操作性：overdue 行核对未查到回执仍是 overdue，后台也不会把它当到期行领取。</summary>
    [Fact]
    public async Task Reconcile_KeepsDisposition_WhenReceiptIsStillMissing()
    {
        _gameServer.DeduplicateByKey = false;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;
        await _dispatcher.DeliverAsync(OrderId);
        _clock.AdvanceSeconds(601);
        _gameServer.NextNotFinal = true;
        await _dispatcher.DispatchDueAsync("worker");
        var overdue = await PurchaseAsync();
        Assert.Equal(FulfillmentReasons.Overdue, overdue.FailureReason);

        // 核对：替身回未终局（查无记录），行还原为 overdue，重试时刻为空，可操作性不变。
        _gameServer.NextNotFinal = true;
        var reconciled = await _dispatcher.ReconcileAsync(overdue.Id, "operator");
        Assert.Equal(FulfillmentOutcome.Review, reconciled.Outcome);
        var restored = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, restored.Status);
        Assert.Equal(FulfillmentReasons.Overdue, restored.FailureReason);
        Assert.Null(restored.NextRetryAt);
        Assert.Null(restored.LeaseOwner);
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(restored));
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(1, _gameServer.GrantCalls);
        _clock.AdvanceSeconds(10_000);
        Assert.Equal(0, await _dispatcher.DispatchDueAsync("worker"));
    }

    /// <summary>d. 结果不明的行在核对阶段前置门失败（角色被删）：只写 outcome-unknown，不写成可重投的 target-invalid，也不发放。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GateFailureDuringReconcile_ReviewsAsOutcomeUnknown(bool dedup)
    {
        _gameServer.DeduplicateByKey = dedup;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.DropNextAckAfterPersist = true;
        await _dispatcher.DeliverAsync(OrderId);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await PurchaseAsync()).Status);
        await _db.Updateable<GamePlayerEntity>().SetColumns(player => player.IsDeleted == true).Where(player => player.Id == PlayerId).ExecuteCommandAsync();

        _clock.AdvanceSeconds(5);
        Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));

        var ledger = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
        Assert.Equal(FulfillmentReasons.OutcomeUnknown, ledger.FailureReason);
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(ledger));
        Assert.Equal(FulfillmentOutcome.Review, (await _dispatcher.RetryManuallyAsync(ledger.Id)).Outcome);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(0, _gameServer.QueryCalls);
    }

    /// <summary>e. 发送前失败：退避中的行核对未查到回执仍可投递；四次拒绝后 not-sent-exhausted 可重发，重发恰一次投递。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreSendFailure_RemainsRedeliverable_AfterReconcile_AndResendDeliversOnce(bool dedup)
    {
        _gameServer.DeduplicateByKey = dedup;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
        await _dispatcher.DeliverAsync(OrderId);
        var pending = await PurchaseAsync();
        Assert.Equal(FulfillmentReasons.NotSent, pending.FailureReason);
        Assert.Equal(FulfillmentReasons.Disposition.Redeliverable, FulfillmentReasons.Classify(pending));

        // 人工核对发放意图：替身查无记录 → 还原为退避中的发放意图，原因与重试时刻不变。
        _gameServer.NextNotFinal = true;
        var reconciled = await _dispatcher.ReconcileAsync(pending.Id, "operator");
        Assert.Equal(FulfillmentOutcome.Review, reconciled.Outcome);
        var restored = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, restored.Status);
        Assert.Equal(FulfillmentReasons.NotSent, restored.FailureReason);
        Assert.Equal(pending.NextRetryAt, restored.NextRetryAt);
        Assert.Equal(0, _gameServer.GrantsDelivered);

        // 后台按退避重投三次都被发送前失败：第四次后转 not-sent-exhausted（可重投），发放次数仍为 0。
        foreach (var backoff in new long[] { 5, 30, 120 })
        {
            _clock.AdvanceSeconds(backoff);
            _gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            Assert.Equal(1, await _dispatcher.DispatchDueAsync("worker"));
        }

        var exhausted = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, exhausted.Status);
        Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
        Assert.Equal(4, exhausted.AttemptCount);
        Assert.Equal(FulfillmentReasons.Disposition.Redeliverable, FulfillmentReasons.Classify(exhausted));
        Assert.Equal(4, _gameServer.GrantCalls);
        Assert.Equal(0, _gameServer.GrantsDelivered);

        _gameServer.NextBusinessCode = null;
        var settled = await _dispatcher.RetryManuallyAsync(exhausted.Id);
        Assert.True(settled.IsSettled);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await OrderAsync()).Status);
        Assert.Equal(100, (await PlayerAsync()).AllRecharge);
        Assert.Equal(5, _gameServer.GrantCalls);
        Assert.Equal(1, _gameServer.GrantsDelivered);
    }

    /// <summary>f. 并发 resend 同一行至多一次投递：条件更新仲裁，只有一方复位并投递，另一方按已入账或忙回放。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentResend_DeliversAtMostOnce(bool dedup)
    {
        _gameServer.DeduplicateByKey = dedup;
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        var ledger = await _intents.EnsurePurchaseIntentAsync(await OrderAsync());
        await _db.Updateable<GamePlayerOrderFulfillmentEntity>()
            .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.Review, FailureReason = FulfillmentReasons.NotSentExhausted, NextRetryAt = null, AttemptCount = 4 })
            .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
        _gameServer.AfterGrant = () => Task.Delay(300);

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => FulfillmentTestDatabase.SeparateRequestAsync(() => _dispatcher.RetryManuallyAsync(ledger.Id))));

        Assert.Equal(1, _gameServer.GrantCalls);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await PurchaseAsync()).Status);
        Assert.Equal(100, (await PlayerAsync()).AllRecharge);
        Assert.All(results, result => Assert.Contains(result.Outcome, new[] { FulfillmentOutcome.Settled, FulfillmentOutcome.Review, FulfillmentOutcome.Busy }));
    }

    /// <summary>原因清单封闭：三类待人工原因互不重叠并覆盖全部待人工原因码，分类口径固定，未登记原因按只核对处理。</summary>
    [Fact]
    public void ReasonCatalog_ClassifiesEveryCode()
    {
        var reviewSets = FulfillmentReasons.RedeliverableReviewReasons.Concat(FulfillmentReasons.ReconcileOnlyReviewReasons).Concat(FulfillmentReasons.BlockedReviewReasons).ToList();
        Assert.Equal(reviewSets.Count, reviewSets.Distinct().Count());
        Assert.Equal(16, reviewSets.Count);
        Assert.Contains(FulfillmentReasons.CurrencyMissing, FulfillmentReasons.BlockedReviewReasons);

        GamePlayerOrderFulfillmentEntity Row(GamePlayerOrderFulfillmentStatusEnum status, string? reason)
        {
            return new GamePlayerOrderFulfillmentEntity { Status = status, FailureReason = reason ?? string.Empty, Type = GamePlayerOrderFulfillmentTypeEnum.Purchase };
        }

        Assert.Equal(FulfillmentReasons.Disposition.Settled, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Success, null)));
        Assert.Equal(FulfillmentReasons.Disposition.Settled, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Voided, FulfillmentReasons.OrderAlreadyShipped)));
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, FulfillmentReasons.ReceiptUnconfirmed)));
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.InFlight, null)));
        Assert.Equal(FulfillmentReasons.Disposition.Redeliverable, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Pending, null)));
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Pending, FulfillmentReasons.Rejected)));
        foreach (var code in FulfillmentReasons.RedeliverableReviewReasons)
        {
            Assert.Equal(FulfillmentReasons.Disposition.Redeliverable, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Review, code)));
        }

        foreach (var code in FulfillmentReasons.ReconcileOnlyReviewReasons)
        {
            Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Review, code)));
        }

        foreach (var code in FulfillmentReasons.BlockedReviewReasons)
        {
            Assert.Equal(FulfillmentReasons.Disposition.Blocked, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Review, code)));
        }

        // 未登记的原因按只核对处理（宁可少发不可双发）。
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Review, "something-new")));
        Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(Row(GamePlayerOrderFulfillmentStatusEnum.Review, null)));
    }

    /// <summary>③ 快照摘要：旧快照（无摘要）与摘要不一致的内容都转 grant-spec-unverified，不发出任何道具标识；内容恢复已验证后可重发。</summary>
    [Theory]
    [InlineData("")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task UnverifiedSnapshot_ReviewsWithoutDelivery_UntilContentIsVerified(string grantDigest)
    {
        await FulfillmentTestSeed.SeedAsync(_db, OrderId);
        // 旧网页商城快照：道具 Id 存的是商品主键 941500777，没有建单方摘要（或摘要对不上）。
        var legacy = JsonHelper.Serialize(new GamePlayerOrderRewardSnapshot
        {
            PlayerId = PlayerId, ProductId = "941500777", Amount = 100, IsNeedPay = true,
            RewardsItem = new List<GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse> { new() { Id = 941500777, Count = 1 } }
        });
        await FulfillmentTestSeed.RewriteContentAsync(_db, OrderId, legacy, grantDigest);
        Assert.False(FulfillmentItems.IsVerified(await OrderAsync()));

        var result = await _dispatcher.DeliverAsync(OrderId);

        Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
        var ledger = await PurchaseAsync();
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
        Assert.Equal(FulfillmentReasons.GrantSpecUnverified, ledger.FailureReason);
        Assert.Equal(FulfillmentReasons.Disposition.Redeliverable, FulfillmentReasons.Classify(ledger));
        Assert.Equal(0, _gameServer.GrantCalls);
        Assert.Empty(_gameServer.SeenItems);
        Assert.Equal("[]", ledger.ItemsJson);

        // 内容改回已验证快照（摘要同源计算）后人工补发照常结算，道具 Id 是快照里的值。
        await FulfillmentTestSeed.RewriteContentAsync(_db, OrderId, FulfillmentTestSeed.Content, FulfillmentItems.CanonicalDigest(FulfillmentTestSeed.Content));
        Assert.True(FulfillmentItems.IsVerified(await OrderAsync()));
        Assert.True((await _dispatcher.RetryManuallyAsync(ledger.Id)).IsSettled);
        Assert.Equal(1, _gameServer.GrantsDelivered);
        var deliveredItems = Assert.Single(_gameServer.SeenItems);
        var deliveredItem = Assert.Single(deliveredItems);
        Assert.Equal(1, deliveredItem.Key);
        Assert.Equal(10, deliveredItem.Value);
    }

    private Task<GamePlayerOrderFulfillmentEntity> PurchaseAsync()
    {
        return _intents.FindPurchaseAsync(ReadServiceTestAuthorization.ApplicationId, OrderId)!;
    }

    private Task<GamePlayerOrderEntity> OrderAsync()
    {
        return _db.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == OrderId);
    }

    private Task<GamePlayerEntity> PlayerAsync()
    {
        return _db.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == PlayerId);
    }

    public void Dispose()
    {
        _db.Dispose();
        _dbOwnership.Dispose();
    }
}