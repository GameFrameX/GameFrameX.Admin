using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 支付确认、统一发货账本投递、回执核对、退避重投、转人工与补发、租约互斥、对账修复与退款登记的契约测试；游戏服为按意图键幂等持久回执的假实现。
/// </summary>
public sealed class GamePlayerOrderFulfillmentTests
{
    [Fact]
    public async Task ChannelTransactionBelongsToItsEnvironmentAndMerchant()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var service = fixture.CreatePaymentService();
            var pairs = new[] { new { Environment = "sandbox", Merchant = "merchant-A" }, new { Environment = "release", Merchant = "merchant-A" }, new { Environment = "release", Merchant = "merchant-B" } };
            foreach (var pair in pairs)
            {
                var order = await fixture.CreateOrderAsync(600, "100001");
                await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>()
                    .SetColumns(row => new GamePlayerOrderEntity { Environment = pair.Environment, MerchantScope = pair.Merchant })
                    .Where(row => row.Id == order.Id).ExecuteCommandAsync();
                var fact = GamePlayerOrderFulfillmentFixture.Fact(order, transactionId: "fixture-provider-id") with { MerchantScope = pair.Merchant };
                var result = await service.ConfirmPaidAsync(fixture.ApplicationId, pair.Environment, fact);
                Assert.Equal(ChannelTransactionResult.Confirmed, result.Result);
                Assert.Equal(ChannelTransactionResult.Duplicate, (await service.ConfirmPaidAsync(fixture.ApplicationId, pair.Environment, fact)).Result);
            }
            var another = await fixture.CreateOrderAsync(600, "100001");
            var conflict = GamePlayerOrderFulfillmentFixture.Fact(another, transactionId: "fixture-provider-id") with { MerchantScope = "merchant-A" };
            Assert.Equal(ChannelTransactionResult.Conflict, (await service.ConfirmPaidAsync(fixture.ApplicationId, "sandbox", conflict)).Result);
            Assert.Equal(3, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task FirstDelivery_SettlesLedgerOrderAndReceipt_WithSingleGrant()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();

            Assert.Equal("txn-" + order.OrderId, order.ProviderTransactionId);
            var intent = await fixture.LedgerAsync(order);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.ApplicationId, order.OrderId), intent.IdempotencyKey);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, intent.Status);
            Assert.Equal(0, intent.AttemptCount);

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.True(result.IsSettled);
            Assert.Equal(FulfillmentOutcome.Settled, result.Outcome);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(intent.IdempotencyKey, Assert.Single(fixture.GameServer.SeenKeys));
            Assert.Equal(order.OrderId, Assert.Single(fixture.GameServer.SeenOrders));
            var settled = await fixture.ReloadAsync(order);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, settled.Status);
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
            Assert.Null(ledger.FailureReason);
            Assert.False(string.IsNullOrEmpty(ledger.ReceiptId));
            Assert.True(ledger.CommittedAt > 0);
            Assert.Equal(1, ledger.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds, ledger.FirstAttemptAt);
            Assert.Null(ledger.NextRetryAt);
            Assert.Null(ledger.LeaseOwner);
            var transactions = await fixture.Db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync();
            Assert.Equal(ChannelTransactionResult.Confirmed, Assert.Single(transactions).Result);

            // 已结算的账本行不再投递：后台领取与内联入口都只读回既有事实。
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.True((await fixture.Dispatcher.DeliverAsync(order.Id)).IsSettled);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
        }
    }

    [Theory]
    [InlineData("sandbox", 0)]
    [InlineData("release", 12800)]
    public async Task PlayerRechargeIsCreditedOnlyForReleasePlayer_AndExactlyOnce(string environment, long expected)
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            await fixture.Db.MainDb.Updateable<GamePlayerOrderPolicyEntity>().SetColumns(row => row.Environment == environment)
                .Where(row => row.ApplicationId == fixture.ApplicationId).ExecuteCommandAsync();
            await fixture.Db.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsSandbox == (environment == GamePlayerOrderEnvironment.Sandbox))
                .Where(row => row.Id == GamePlayerOrderTestContext.PlayerId).ExecuteCommandAsync();
            var order = await fixture.CreateOrderAsync();
            await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, environment, GamePlayerOrderFulfillmentFixture.Fact(order));
            await fixture.Dispatcher.DispatchDueAsync("first");
            // 重复支付通知不新建意图，第二轮领取无行可投。
            await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, environment, GamePlayerOrderFulfillmentFixture.Fact(order));
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("second"));
            var player = await fixture.PlayerAsync(GamePlayerOrderTestContext.PlayerId);
            Assert.Equal(expected, (long)(player.AllRecharge ?? 0));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task ConfirmPaid_DuplicateTransaction_IsIdempotent_AndDifferentTransactionOnPaidOrder_IsConflict()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            var payment = fixture.CreatePaymentService();

            var first = await payment.ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));
            var duplicate = await payment.ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));
            var conflict = await payment.ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order, transactionId: "txn-other"));

            Assert.Equal(ChannelTransactionResult.Confirmed, first.Result);
            Assert.True(first.NewlyPaid);
            Assert.Equal(ChannelTransactionResult.Duplicate, duplicate.Result);
            Assert.False(duplicate.NewlyPaid);
            Assert.Equal(ChannelTransactionResult.Conflict, conflict.Result);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
            // 重复通知不新增流水行；串单的冲突流水被隔离留档。
            var results = (await fixture.Db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync()).Select(row => row.Result).Order().ToList();
            Assert.Equal(new[] { ChannelTransactionResult.Confirmed, ChannelTransactionResult.Conflict }, results);
        }
    }

    [Fact]
    public async Task ConfirmPaid_AmountMismatch_IsIsolated_WithoutLedgerOrGrant()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync(amountMinor: 12800);

            var outcome = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox,
                GamePlayerOrderFulfillmentFixture.Fact(order, amountMinor: 12799));

            Assert.Equal(ChannelTransactionResult.Rejected, outcome.Result);
            Assert.Equal(GamePlayerOrderPaymentRejectionReasons.AmountMismatch, outcome.Reason);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Empty(await fixture.Db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task ConfirmPaid_CallbackBeforeOrder_IsUnbound_ThenBindsWhenOrderExists()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            // 先以尚未建单的商户单号到达：查无订单，不登记流水。
            var early = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox,
                new GamePlayerOrderPaymentFact { Channel = "wechatminigame", OutTradeNo = "PO261217NOTCREATE00000000000", ProviderTransactionId = "txn-early", AmountMinor = 12800, Currency = "CNY", PaidAt = 1_800_000_050 });

            Assert.Equal(ChannelTransactionResult.Unbound, early.Result);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());

            var late = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));
            Assert.Equal(ChannelTransactionResult.Confirmed, late.Result);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().CountAsync());
            Assert.Equal(0, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task ConfirmPaid_AfterClosedUnpaid_ReopensAsPaid_AndStillCreatesLedger()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>()
                .SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Voided)
                .Where(row => row.Id == order.Id).ExecuteCommandAsync();

            var outcome = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));

            // 关单后到账的真实扣款照常登记为已付，并按原单发货，不转入人工核对。
            Assert.Equal(ChannelTransactionResult.Confirmed, outcome.Result);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task LostAck_MovesToAwaitingReceipt_ThenReceiptQuerySettlesWithoutSecondGrant()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.Equal(FulfillmentOutcome.Retry, result.Outcome);
            Assert.False(result.IsSettled);
            var waiting = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, waiting.Status);
            Assert.Equal(1, waiting.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, waiting.NextRetryAt);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            // 未到重试时刻不推进。
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            // 到达下次尝试时刻后不再盲目重投，而是按原意图键核对回执并结算。
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(2, fixture.GameServer.SeenKeys.Count(key => key == waiting.IdempotencyKey));
            var settled = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, settled.Status);
            Assert.Equal(1, settled.AttemptCount);
            Assert.False(string.IsNullOrEmpty(settled.ReceiptId));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
        }
    }

    [Fact]
    public async Task TransportFailureBeforeProcessing_OnlyQueriesReceiptUntilProvenOtherwise()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.FailNext();

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.Equal(FulfillmentOutcome.Retry, result.Outcome);
            var waiting = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, waiting.Status);
            Assert.Equal(1, waiting.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, waiting.NextRetryAt);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);

            fixture.Clock.AdvanceSeconds(5);
            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            // 传输失败结果未知：只核对、不重投；查无记录时继续等待，订单保持未发货。
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.All(fixture.GameServer.SeenKeys, key => Assert.Equal(waiting.IdempotencyKey, key));
            var still = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, still.Status);
            Assert.Equal(1, still.AttemptCount);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task UnknownResponse_OnlyQueriesReceiptWithBackoff()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextNotFinal = true;

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.Equal(FulfillmentOutcome.Retry, result.Outcome);
            var first = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, first.Status);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, first.NextRetryAt);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.QueryCalls);
            for (var check = 1; check <= 4; check++)
            {
                fixture.GameServer.NextNotFinal = true;
                fixture.Clock.AdvanceSeconds(check == 1 ? 5 : 30);
                Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
                var waiting = await fixture.LedgerAsync(order);
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, waiting.Status);
                Assert.Equal("receipt-unconfirmed", waiting.FailureReason);
                Assert.Equal(1, waiting.AttemptCount);
                Assert.Equal(1, fixture.GameServer.GrantCalls);
                Assert.Equal(check, fixture.GameServer.QueryCalls);
                Assert.Equal(0, fixture.GameServer.ReceiptCount);
            }
        }
    }

    [Fact]
    public async Task NotFinalGrantReceipt_IsQueriedLater_AndSettlesWithoutResend()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextNotFinal = true;

            Assert.Equal(FulfillmentOutcome.Retry, (await fixture.Dispatcher.DeliverAsync(order.Id)).Outcome);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await fixture.LedgerAsync(order)).Status);

            // 游戏服已持久回执：下一轮核对拿到终局回执即结算，不再发第二次。
            fixture.GameServer.PersistReceipt((await fixture.LedgerAsync(order)).IdempotencyKey);
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Theory]
    [InlineData("final", GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt)]
    [InlineData("granted", GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt)]
    public async Task IncompleteReceiptCannotSettleOriginalOrder(string missing, GamePlayerOrderFulfillmentStatusEnum expected)
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.OmitAckField = missing;
            await fixture.Dispatcher.DispatchDueAsync("worker");
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(expected, ledger.Status);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
        }
    }

    [Theory]
    [InlineData("receiptId")]
    [InlineData("committedAt")]
    [InlineData("orderId")]
    [InlineData("idempotencyKey")]
    public async Task InvalidOrMismatchedReceipt_MovesToReview_WithoutSettlement(string missing)
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.OmitAckField = missing;
            await fixture.Dispatcher.DispatchDueAsync("worker");
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("receipt-mismatch", ledger.FailureReason);
            var reloaded = await fixture.ReloadAsync(order);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, reloaded.Status);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task PreSendFailure_BacksOffWithSameKey_ThenRetries()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var key = (await fixture.LedgerAsync(order)).IdempotencyKey;
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.Equal(FulfillmentOutcome.Rejected, result.Outcome);
            var pending = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, pending.Status);
            Assert.Equal(FulfillmentReasons.NotSent, pending.FailureReason);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, pending.NextRetryAt);
            Assert.Equal(1, pending.AttemptCount);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(2, fixture.GameServer.GrantCalls);
            Assert.Equal(new[] { key, key }, fixture.GameServer.SeenKeys);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
        }
    }

    [Fact]
    public async Task FourRejections_MoveToReview_ThenManualRetryGrantsExactlyOncePerCall()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            // 首投被拒后在 5、30、120 秒重投；第 4 次仍被拒即转人工，之后后台不再领取。
            var attempts = 0;
            foreach (var delay in new[] { 5, 30, 120 })
            {
                fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
                Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
                attempts++;
                var ledger = await fixture.LedgerAsync(order);
                Assert.Equal(attempts, fixture.GameServer.GrantCalls);
                Assert.Equal(attempts, ledger.AttemptCount);
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, ledger.Status);
                Assert.Equal(FulfillmentReasons.NotSent, ledger.FailureReason);
                Assert.Null(ledger.ReceiverReceipt);
                Assert.Equal(fixture.Clock.UnixSeconds + delay, ledger.NextRetryAt);
                fixture.Clock.AdvanceSeconds(delay);
            }
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            var exhausted = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, exhausted.Status);
            Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
            Assert.Null(exhausted.ReceiverReceipt);
            Assert.Equal(4, exhausted.AttemptCount);
            Assert.Null(exhausted.NextRetryAt);
            Assert.Equal(4, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(FulfillmentOutcome.Review, (await fixture.Dispatcher.DeliverAsync(order.Id)).Outcome);
            Assert.Equal(4, fixture.GameServer.GrantCalls);

            // 人工补发只换取一次投递且次数不清零：已耗尽的行再次被拒立即回到人工，不安排自动重投。
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            var rejected = await fixture.Dispatcher.RetryManuallyAsync(exhausted.Id);
            Assert.Equal(FulfillmentOutcome.Review, rejected.Outcome);
            Assert.Contains("NameResolutionError", rejected.Message);
            var onceMore = await fixture.LedgerAsync(order);
            Assert.Equal(5, onceMore.AttemptCount);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, onceMore.Status);
            Assert.Equal(FulfillmentReasons.NotSentExhausted, onceMore.FailureReason);
            Assert.Null(onceMore.NextRetryAt);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(5, fixture.GameServer.GrantCalls);

            var settled = await fixture.Dispatcher.RetryManuallyAsync(onceMore.Id);
            Assert.True(settled.IsSettled);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(6, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task ManualRetry_NeverResendsUnknownOutcomeRows_ReconcileSettlesOnce_WhenReceiptTurnsCorrect()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.TamperNextAckOrderId = true;
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.ReceiptMismatch, ledger.FailureReason);
            Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(ledger));

            // 错回执属于结果不明（请求已到达游戏服）：人工补发被拒且不再投递，只允许核对。
            var refused = await fixture.Dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(FulfillmentOutcome.Review, refused.Outcome);
            Assert.Contains("只能核对", refused.Message, StringComparison.Ordinal);
            Assert.Equal(FulfillmentReasons.ReceiptMismatch, (await fixture.LedgerAsync(order)).FailureReason);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);

            // 核对只查回执：查询路径回的是真实回执（错回执只出现在投递应答上），核对恰好结算一次，不重复投递、不重复累充。
            var settled = await fixture.Dispatcher.ReconcileAsync(ledger.Id, "operator");
            Assert.True(settled.IsSettled);
            Assert.Equal(1, (await fixture.LedgerAsync(order)).AttemptCount);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            // 夹具按沙盒确认支付：沙盒订单不累充，结算一次也不会把累充从 0 改变。
            Assert.Equal(0, (await fixture.PlayerAsync(GamePlayerOrderTestContext.PlayerId)).AllRecharge ?? 0);

            // 退款冻结的行不能通过补发绕过：补发不改变账本行，也不投递。
            // 第二笔单用可重复购买的商品，避免被同赛季一次性权益的在途占位拒绝。
            var frozen = await fixture.CreatePaidOrderAsync(600, "100001");
            await fixture.Refunds.RequestAsync(frozen, "player-request", 0);
            var frozenLedger = await fixture.LedgerAsync(frozen);
            var frozenRefused = await fixture.Dispatcher.RetryManuallyAsync(frozenLedger.Id);
            Assert.Equal(FulfillmentOutcome.Review, frozenRefused.Outcome);
            Assert.Equal(frozenLedger.Status, (await fixture.LedgerAsync(frozen)).Status);
            Assert.Equal(FulfillmentReasons.RefundFreeze, (await fixture.LedgerAsync(frozen)).FailureReason);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task Compensate_RejectedOnce_MovesToReview_AndBlocksAnotherCompensation()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            await fixture.Dispatcher.DispatchDueAsync("worker-a");
            var compensate = await fixture.Intents.CreateCompensateIntentAsync(order, 9);
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;

            var result = await fixture.Dispatcher.DispatchAsync(compensate.Id, "worker-a");

            // 人工补偿没有自动重投：一次发送前失败即转人工。
            Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
            Assert.StartsWith("请求未发出：", result.Message);
            Assert.Contains("NameResolutionError", result.Message);
            var ledger = await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync(row => row.Id == compensate.Id);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.NotSentExhausted, ledger.FailureReason);
            Assert.Equal(1, ledger.AttemptCount);
            Assert.Null(ledger.NextRetryAt);
            Assert.Equal(2, fixture.GameServer.GrantCalls);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
        }
    }

    [Fact]
    public async Task Compensate_InFlight_BlocksAnotherCompensation()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            await fixture.Dispatcher.DispatchDueAsync("worker-a");
            var first = await fixture.Intents.CreateCompensateIntentAsync(order, 9);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, first.Status);

            var blocked = await Assert.ThrowsAsync<FulfillmentException>(() => fixture.Intents.CreateCompensateIntentAsync(order, 10));

            Assert.Equal("compensation-in-progress", blocked.Code);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync(row => row.Type == GamePlayerOrderFulfillmentTypeEnum.Compensate));
        }
    }

    [Fact]
    public async Task MismatchedAck_IsMovedToReview_AndNeverSettled()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.TamperNextAckOrderId = true;

            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("receipt-mismatch", ledger.FailureReason);
            var reloaded = await fixture.ReloadAsync(order);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, reloaded.Status);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task OverdueLedger_MovesToReviewAfterThreshold()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            fixture.Options.ReviewAfterSeconds = 100;
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextNotFinal = true;
            await fixture.Dispatcher.DispatchDueAsync("worker-a");
            fixture.Clock.AdvanceSeconds(101);
            fixture.GameServer.NextNotFinal = true;
            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("overdue", ledger.FailureReason);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            // 首次投递得到未终局应答不计入核对；超龄后的一轮核对才发现已逾期。
            Assert.Equal(1, fixture.GameServer.QueryCalls);
        }
    }

    [Fact]
    public async Task MissingConfirmedChannelTransaction_MovesToReview_WithoutSending()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            await fixture.Db.MainDb.Deleteable<GamePlayerOrderChannelTransactionEntity>().Where(row => row.OrderId == order.Id).ExecuteCommandAsync();

            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("payment-unverified", ledger.FailureReason);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task PlayerNotOwnedByOrderAccount_MovesToReview_WithoutSending()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            await fixture.Db.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.UserId == GamePlayerOrderTestContext.ForeignUserId)
                .Where(row => row.Id == GamePlayerOrderTestContext.PlayerId).ExecuteCommandAsync();

            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("target-invalid", ledger.FailureReason);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task AlreadyShippedOrder_VoidsPurchaseRow_WithoutSending()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Shipped)
                .Where(row => row.Id == order.Id).ExecuteCommandAsync();

            var result = await fixture.Dispatcher.DeliverAsync(order.Id);

            Assert.Equal(FulfillmentOutcome.Voided, result.Outcome);
            Assert.True(result.IsSettled);
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Voided, ledger.Status);
            Assert.Equal("order-already-shipped", ledger.FailureReason);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task RefundRequestedBeforeDispatch_FreezesLedger_AndVoidsWithoutSending()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();

            var refund = await fixture.Refunds.RequestAsync(order, "player-request", 7);
            Assert.Equal(7, refund.OperatorId);
            Assert.Equal(FulfillmentKeys.Refund(fixture.ApplicationId, order.OrderId), refund.IdempotencyKey);
            var repeated = await fixture.Refunds.RequestAsync(order, "other", 8);
            Assert.Equal(refund.Id, repeated.Id);
            Assert.Equal(7, repeated.OperatorId);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            var purchase = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, purchase.Status);
            Assert.Equal("refund-freeze", purchase.FailureReason);
            Assert.Equal(GamePlayerOrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(FulfillmentOutcome.Review, (await fixture.Dispatcher.DeliverAsync(order.Id)).Outcome);
            Assert.Equal(0, fixture.GameServer.GrantCalls);

            var confirmed = await fixture.Refunds.ConfirmAsync(order.Id);
            Assert.Equal(FulfillmentOutcome.Voided, confirmed.Outcome);
            Assert.Equal(GamePlayerOrderStatusEnum.Voided, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Voided, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Voided, (await fixture.Intents.FindRefundAsync(fixture.ApplicationId, order.Id))!.Status);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
        }
    }

    [Fact]
    public async Task RefundAfterSettlement_RecordsOnly_PreservesReceipt_AndNeverRedispatches()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("first"));
            var settled = await fixture.ReloadAsync(order);
            var receiptId = (await fixture.LedgerAsync(order)).ReceiptId;
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, settled.Status);
            Assert.False(string.IsNullOrWhiteSpace(receiptId));

            await fixture.Refunds.RequestAsync(order, "player-request", 0);
            var confirmed = await fixture.Refunds.ConfirmAsync(order.Id);

            // 直连订单已发放后的退款只登记、不扣回：账本行作废并写明原因，订单推进为已退款。
            Assert.True(confirmed.IsSettled);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("after-refund"));
            var final = await fixture.ReloadAsync(order);
            Assert.Equal(GamePlayerOrderStatusEnum.Refunded, final.Status);
            var purchase = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, purchase.Status);
            Assert.Equal(receiptId, purchase.ReceiptId);
            var refund = await fixture.Intents.FindRefundAsync(fixture.ApplicationId, order.Id)!;
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Voided, refund.Status);
            Assert.Equal(GamePlayerOrderRefundService.RecordedWithoutClawback, refund.FailureReason);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
            Assert.Equal(FulfillmentOutcome.Settled, (await fixture.Refunds.ConfirmAsync(order.Id)).Outcome);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
        }
    }

    [Fact]
    public async Task RefundWhileAckIsOutstanding_QueriesReceiptOnly_ThenRecordsRefund()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            fixture.GameServer.AfterGrant = async () => await fixture.Refunds.RequestAsync(order, "player-request", 0);
            await fixture.Dispatcher.DispatchDueAsync("original");

            // 发放应答丢失时订单已进入退款：先核对，核对前不能作废。
            var frozen = await fixture.LedgerAsync(order);
            // 发放请求在途时登记退款：冻结清掉租约并把核对提前到当下；随后丢失应答的退避写入因租约已失而不生效，
            // 行保持投递中、无租约，由后台循环按「投递中租约过期」接管后只核对不重投。
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.InFlight, frozen.Status);
            Assert.Null(frozen.LeaseOwner);
            Assert.Equal(fixture.Clock.UnixSeconds, frozen.NextRetryAt);
            Assert.Equal(FulfillmentOutcome.Busy, (await fixture.Refunds.ConfirmAsync(order.Id)).Outcome);
            Assert.Equal(GamePlayerOrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(order)).Status);

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("receipt-only"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            // 远端确已发放：账本记成功，但订单已在退款中，不推进为已发货也不累充。
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(order)).Status);
            var player = await fixture.PlayerAsync(GamePlayerOrderTestContext.PlayerId);
            Assert.Equal(0, player.AllRecharge ?? 0);

            var confirmed = await fixture.Refunds.ConfirmAsync(order.Id);
            Assert.True(confirmed.IsSettled);
            Assert.Equal(GamePlayerOrderStatusEnum.Refunded, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
        }
    }

    [Fact]
    public async Task LeaseHeldByAnotherWorker_IsSkipped_AndExpiredLeaseIsTakenOver()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var ledger = await fixture.LedgerAsync(order);
            await fixture.Db.MainDb.Updateable<GamePlayerOrderFulfillmentEntity>()
                .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.InFlight, LeaseOwner = "crashed", LeaseUntil = fixture.Clock.UnixSeconds + 60, AttemptCount = 1, FirstAttemptAt = fixture.Clock.UnixSeconds })
                .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
            // 失联持有者的请求已到达游戏服并持久回执，接管者只能核对入账。
            fixture.GameServer.PersistReceipt(ledger.IdempotencyKey);

            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(FulfillmentOutcome.Busy, (await fixture.Dispatcher.DispatchAsync(ledger.Id, "worker-b")).Outcome);
            Assert.Equal(0, fixture.GameServer.GrantCalls);

            fixture.Clock.AdvanceSeconds(61);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            // 租约过期被接管时只核对，不重投。
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
        }
    }

    [Fact]
    public async Task ExpiredInFlightWithoutRemoteReceipt_StaysAwaitingReceipt()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.FailNext();
            await fixture.Dispatcher.DispatchDueAsync("old");
            var ledger = await fixture.LedgerAsync(order);
            await fixture.Db.MainDb.Updateable<GamePlayerOrderFulfillmentEntity>()
                .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.InFlight, LeaseOwner = "retired", LeaseUntil = 1, NextRetryAt = 1 })
                .Where(row => row.Id == ledger.Id).ExecuteCommandAsync();

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("new"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task TwoWorkers_NeverDeliverTheSameLedgerRowConcurrently()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var ledgerId = (await fixture.LedgerAsync(order)).Id;
            var granted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.GameServer.AfterGrant = async () =>
            {
                granted.TrySetResult();
                await release.Task;
            };

            var holder = fixture.Dispatcher.DispatchDueAsync("worker-a");
            await granted.Task;

            // 持有者还在等应答：另一 worker 既领取不到行，直接推进也返回忙。
            var busy = await fixture.Dispatcher.DispatchAsync(ledgerId, "worker-b");
            Assert.Equal(FulfillmentOutcome.Busy, busy.Outcome);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            var leased = await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync(row => row.Id == ledgerId);
            Assert.Equal("worker-a", leased.LeaseOwner);

            release.TrySetResult();
            Assert.Equal(1, await holder);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Null((await fixture.LedgerAsync(order)).LeaseOwner);
        }
    }

    [Fact]
    public async Task Reconciliation_RebuildsMissingLedger_WithOriginalKey_AndDispatches()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var ledger = await fixture.LedgerAsync(order);
            await fixture.Db.MainDb.Deleteable<GamePlayerOrderFulfillmentEntity>().Where(row => row.Id == ledger.Id).ExecuteCommandAsync();
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            Assert.Equal(1, await fixture.Reconciliation.RepairMissingIntentsAsync());
            Assert.Equal(0, await fixture.Reconciliation.RepairMissingIntentsAsync());
            var rebuilt = await fixture.LedgerAsync(order);
            Assert.Equal(ledger.IdempotencyKey, rebuilt.IdempotencyKey);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, rebuilt.Status);

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
        }
    }

    [Fact]
    public async Task Reconciliation_CountsOverdue_AndBackgroundLoopSettlesUnknownReceipt()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            await fixture.Dispatcher.DispatchDueAsync("worker-a");

            Assert.Equal(0, await fixture.Reconciliation.CountOverdueAsync(3600));
            fixture.Clock.AdvanceSeconds(3601);
            Assert.Equal(1, await fixture.Reconciliation.CountOverdueAsync(3600));

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(0, await fixture.Reconciliation.CountOverdueAsync(3600));
        }
    }
}
