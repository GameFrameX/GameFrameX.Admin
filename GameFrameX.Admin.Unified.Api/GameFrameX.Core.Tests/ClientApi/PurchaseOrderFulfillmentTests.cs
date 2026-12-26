using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GameOrder.Fulfillment;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 支付确认、签名履约投递、回执核对、重试/接管、对账修复与退款冻结的契约测试；游戏服为按同一协议验签的假实现。
/// </summary>
public sealed class PurchaseOrderFulfillmentTests
{
    [Fact]
    public async Task ChannelTransactionBelongsToItsEnvironmentAndMerchant()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var service = fixture.CreatePaymentService();
            var pairs = new[] { new { Environment = "sandbox", Merchant = "merchant-A" }, new { Environment = "release", Merchant = "merchant-A" }, new { Environment = "release", Merchant = "merchant-B" } };
            foreach (var pair in pairs)
            {
                var environment = pair.Environment;
                var merchant = pair.Merchant;
                var order = await fixture.CreateOrderAsync(600, "100001");
                await fixture.Db.MainDb.Updateable<GameOrderEntity>()
                    .SetColumns(row => new GameOrderEntity { Environment = environment, MerchantScope = merchant })
                    .Where(row => row.Id == order.Id).ExecuteCommandAsync();
                var fact = PurchaseOrderFulfillmentFixture.Fact(order, transactionId: "fixture-provider-id") with { MerchantScope = merchant };
                var result = await service.ConfirmPaidAsync(fixture.ApplicationId, environment, fact);
                Assert.Equal(PurchaseOrderTransactionResult.Confirmed, result.Result);
                Assert.Equal(PurchaseOrderTransactionResult.Duplicate, (await service.ConfirmPaidAsync(fixture.ApplicationId, environment, fact)).Result);
            }
            var another = await fixture.CreateOrderAsync(600, "100001");
            var conflict = PurchaseOrderFulfillmentFixture.Fact(another, transactionId: "fixture-provider-id") with { MerchantScope = "merchant-A" };
            Assert.Equal(PurchaseOrderTransactionResult.Conflict, (await service.ConfirmPaidAsync(fixture.ApplicationId, "sandbox", conflict)).Result);
            Assert.Equal(3, await fixture.Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpiredInFlight_QueriesOriginalReceiptBeforeRecovery(bool durable)
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var dispatcher = fixture.CreateDispatcher();
            if (durable)
            {
                fixture.GameServer.DropNextAckAfterPersist = true;
                await dispatcher.DispatchDueAsync("old");
            }
            var intent = await fixture.IntentAsync(order);
            await fixture.Db.MainDb.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { State = PurchaseOrderDeliveryState.InFlight,
                    LeaseOwner = "retired", LeaseUntil = 1, NextAttemptAt = 1 })
                .Where(row => row.Id == intent.Id).ExecuteCommandAsync();
            Assert.Equal(1, await dispatcher.DispatchDueAsync("new"));
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            Assert.Equal(durable ? 1 : 0, fixture.GameServer.FulfillCalls);
            Assert.Equal(durable ? PurchaseOrderDeliveryState.Settled : PurchaseOrderDeliveryState.AwaitingReceipt, (await fixture.IntentAsync(order)).State);
            Assert.Equal(durable ? 1 : 0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("schemaVersion")]
    [InlineData("code")]
    [InlineData("final")]
    [InlineData("granted")]
    [InlineData("committedAt")]
    [InlineData("entitlementRevision")]
    public async Task IncompleteReceiptCannotSettleOriginalOrder(string missing)
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.OmitAckField = missing;
            await fixture.CreateDispatcher().DispatchDueAsync("worker");
            Assert.NotEqual(PurchaseOrderDeliveryState.Settled, (await fixture.ReloadAsync(order)).DeliveryState);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task RefundWhileAckIsOutstandingReturnsToReceiptOnly()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var dispatcher = fixture.CreateDispatcher();
            fixture.GameServer.AfterGrant = async () => Assert.True(await new PurchaseOrderRefundService(fixture.Db.MainDb, fixture.Clock)
                .RequestAsync(fixture.ApplicationId, order.OrderId));
            await dispatcher.DispatchDueAsync("original");
            var frozen = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, frozen.State);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
            await dispatcher.DispatchDueAsync("receipt-only");
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task RefundAfterUnknownReceipt_QueriesWithoutSendingAgain()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            var dispatcher = fixture.CreateDispatcher();
            await dispatcher.DispatchDueAsync("sent");
            var refunds = new PurchaseOrderRefundService(fixture.Db.MainDb, fixture.Clock);
            Assert.True(await refunds.RequestAsync(fixture.ApplicationId, order.OrderId));
            fixture.Clock.AdvanceSeconds(120);
            await dispatcher.DispatchDueAsync("check");
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
            Assert.Equal(PurchaseOrderRefundState.Requested, (await fixture.ReloadAsync(order)).RefundState);
            Assert.Equal(OrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Theory]
    [InlineData("sandbox", 0)]
    [InlineData("release", 12800)]
    public async Task RoleRechargeIsCreditedExactlyOnceInEligibleEnvironment(string environment, long expected)
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            await fixture.Db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>().SetColumns(row => row.Environment == environment)
                .Where(row => row.ApplicationId == fixture.ApplicationId).ExecuteCommandAsync();
            var sandbox = environment == PurchaseOrderEnvironment.Sandbox;
            await fixture.Db.MainDb.Updateable<GameRoleEntity>().SetColumns(row => row.IsSandbox == sandbox)
                .Where(row => row.Id == PurchaseOrderTestContext.PlayerId).ExecuteCommandAsync();
            fixture.Options.FulfillmentTargets[0].Environment = environment;
            fixture.GameServer.ExpectedTarget = PurchaseOrderFulfillmentProtocol.BuildTarget(fixture.ApplicationId, PurchaseOrderTestContext.AreaId, environment);
            var order = await fixture.CreateOrderAsync();
            var fact = PurchaseOrderFulfillmentFixture.Fact(order);
            await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, environment, fact);
            await fixture.CreateDispatcher().DispatchDueAsync("first");
            await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, environment, fact);
            await fixture.CreateDispatcher().DispatchDueAsync("second");
            var role = await fixture.Db.MainDb.Queryable<GameRoleEntity>().SingleAsync(row => row.Id == PurchaseOrderTestContext.PlayerId);
            Assert.Equal(expected, (long)(role.AllRecharge ?? 0));
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task ConfirmPaid_ThenDispatch_SettlesWithMatchingReceipt_AndWritesLedger()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();

            Assert.Equal(PurchaseOrderPaymentState.Paid, order.PaymentState);
            Assert.Equal(OrderStatusEnum.NotShipped, order.Status);
            Assert.Equal(PurchaseOrderDeliveryState.Pending, order.DeliveryState);
            Assert.Equal("txn-" + order.OrderId, order.ProviderTransactionId);
            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderPaymentService.BuildFulfillmentKey(fixture.ApplicationId, order.OrderId), intent.FulfillmentKey);
            Assert.Equal(PurchaseOrderDeliveryState.Pending, intent.State);

            var handled = await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            Assert.Equal(1, handled);
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(0, fixture.GameServer.RejectedCalls);
            Assert.Equal(PurchaseOrderFulfillmentProtocol.BuildTarget(fixture.ApplicationId, order.AreaId, PurchaseOrderEnvironment.Sandbox), Assert.Single(fixture.GameServer.SeenTargets));
            var settled = await fixture.ReloadAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, settled.DeliveryState);
            Assert.False(string.IsNullOrEmpty(settled.ReceiptId));
            Assert.Equal("1", settled.EntitlementRevision);
            var settledIntent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, settledIntent.State);
            Assert.Equal(settled.ReceiptId, settledIntent.ReceiptId);
            Assert.Equal(OrderStatusEnum.Shipped, settled.Status);
            var ledger = await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().SingleAsync();
            Assert.Equal(intent.FulfillmentKey, ledger.IdempotencyKey);
            Assert.Equal(FulfillmentStatusEnum.Success, ledger.Status);
            Assert.Equal(FulfillmentTypeEnum.Purchase, ledger.Type);
            var transactions = await fixture.Db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().ToListAsync();
            Assert.Equal(PurchaseOrderTransactionResult.Confirmed, Assert.Single(transactions).Result);

            // 再跑一轮：已结算的意图不再投递，游戏服只有一笔回执。
            Assert.Equal(0, await fixture.CreateDispatcher().DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
        }
    }

    [Fact]
    public async Task ConfirmPaid_DuplicateTransaction_IsIdempotent_AndDifferentTransactionOnPaidOrder_IsConflict()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            var payment = fixture.CreatePaymentService();

            var first = await payment.ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, PurchaseOrderFulfillmentFixture.Fact(order));
            var duplicate = await payment.ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, PurchaseOrderFulfillmentFixture.Fact(order));
            var conflict = await payment.ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, PurchaseOrderFulfillmentFixture.Fact(order, transactionId: "txn-other"));

            Assert.Equal(PurchaseOrderTransactionResult.Confirmed, first.Result);
            Assert.True(first.NewlyPaid);
            Assert.Equal(PurchaseOrderTransactionResult.Duplicate, duplicate.Result);
            Assert.False(duplicate.NewlyPaid);
            Assert.Equal(PurchaseOrderTransactionResult.Conflict, conflict.Result);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GameOrderEntity>().CountAsync());
            // 重复通知不新增流水行；串单的冲突流水被隔离留档。
            var results = (await fixture.Db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().ToListAsync()).Select(row => row.Result).Order().ToList();
            Assert.Equal(new[] { "confirmed", "conflict" }, results);
        }
    }

    [Fact]
    public async Task ConfirmPaid_AmountMismatch_IsIsolated_WithoutIntentOrGrant()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync(amountMinor: 12800);

            var outcome = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox,
                PurchaseOrderFulfillmentFixture.Fact(order, amountMinor: 12799));

            Assert.Equal(PurchaseOrderTransactionResult.Mismatch, outcome.Result);
            var unchanged = await fixture.ReloadAsync(order);
            Assert.Equal(PurchaseOrderPaymentState.PendingPayment, unchanged.PaymentState);
            Assert.Equal(PurchaseOrderDeliveryState.None, unchanged.DeliveryState);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(0, await fixture.CreateDispatcher().DispatchDueAsync("worker-a"));
            Assert.Equal(0, fixture.GameServer.FulfillCalls);
            Assert.Equal(PurchaseOrderTransactionResult.Mismatch, (await fixture.Db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().SingleAsync()).Result);
        }
    }

    [Fact]
    public async Task ConfirmPaid_CallbackBeforeOrder_IsUnbound_ThenBindsWhenOrderExists()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            var fact = PurchaseOrderFulfillmentFixture.Fact(order);
            // 先以尚未建单的商户单号到达：查无订单，进入待绑定区。
            var early = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox,
                new PurchaseOrderPaymentFact { Channel = "wechatminigame", OutTradeNo = "PO261217NOTCREATE00000000000", ProviderTransactionId = "txn-early", AmountMinor = 12800, Currency = "CNY", PaidAt = 1_800_000_050 });

            Assert.Equal(PurchaseOrderTransactionResult.Unbound, early.Result);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());

            var late = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, fact);
            Assert.Equal(PurchaseOrderTransactionResult.Confirmed, late.Result);
            Assert.Equal(PurchaseOrderPaymentState.Paid, (await fixture.ReloadAsync(order)).PaymentState);
            Assert.Equal(2, await fixture.Db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().CountAsync());
            Assert.Equal(0, fixture.GameServer.FulfillCalls);
        }
    }

    [Fact]
    public async Task ConfirmPaid_AfterClosedUnpaid_RecordsLatePaid_AndStillCreatesIntent()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            await fixture.Db.MainDb.Updateable<GameOrderEntity>()
                .SetColumns(row => row.PaymentState == PurchaseOrderPaymentState.ClosedUnpaid)
                .Where(row => row.Id == order.Id).ExecuteCommandAsync();

            var outcome = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, PurchaseOrderFulfillmentFixture.Fact(order));

            Assert.True(outcome.LatePaid);
            Assert.Equal(PurchaseOrderPaymentState.LatePaid, (await fixture.ReloadAsync(order)).PaymentState);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task LostAck_ThenReceiptQuery_SettlesWithoutSecondGrant()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            var dispatcher = fixture.CreateDispatcher();

            await dispatcher.DispatchDueAsync("worker-a");
            var waiting = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, waiting.State);
            Assert.Equal(PurchaseOrderDeliveryState.Pending, (await fixture.ReloadAsync(order)).DeliveryState);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);

            // 到达下次尝试时刻后不再盲目重投，而是先按原意图核对回执并结算。
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.ReloadAsync(order)).DeliveryState);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
        }
    }

    [Fact]
    public async Task TransportFailureBeforeProcessing_VerifiesReceiptWithoutResending()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.FailNext();
            var dispatcher = fixture.CreateDispatcher();
            var intent = await fixture.IntentAsync(order);

            await dispatcher.DispatchDueAsync("worker-a");
            var waiting = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, waiting.State);
            Assert.Equal(1, waiting.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, waiting.NextAttemptAt);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);

            fixture.Clock.AdvanceSeconds(5);
            await dispatcher.DispatchDueAsync("worker-a");

            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            // 每次请求（含失败的那次与回执查询）都使用新的随机数。
            Assert.Equal(2, fixture.GameServer.SeenNonces.Distinct().Count());
            Assert.All(fixture.GameServer.SeenEventIds, eventId => Assert.Equal(intent.EventId, eventId));
            Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, (await fixture.IntentAsync(order)).State);
        }
    }

    [Fact]
    public async Task UnknownResponse_OnlyQueriesReceiptWithBackoff()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextFulfillCode = PurchaseOrderFulfillmentProtocol.CodeUnknown;
            var dispatcher = fixture.CreateDispatcher();

            await dispatcher.DispatchDueAsync("worker-a");
            var first = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, first.State);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, first.NextAttemptAt);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);

            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(0, fixture.GameServer.ReceiptCalls);
            for (var check = 1; check <= 4; check++)
            {
                fixture.Clock.AdvanceSeconds(check == 1 ? 5 : 30);
                Assert.Equal(1, await dispatcher.DispatchDueAsync("worker-a"));
                var waiting = await fixture.IntentAsync(order);
                Assert.Equal(PurchaseOrderDeliveryState.AwaitingReceipt, waiting.State);
                Assert.Equal(1, waiting.AttemptCount);
                Assert.Equal(1, fixture.GameServer.FulfillCalls);
                Assert.Equal(check, fixture.GameServer.ReceiptCalls);
                Assert.Equal(0, fixture.GameServer.ReceiptCount);
            }
        }
    }

    [Fact]
    public async Task UnknownThenFinalNegativeReceipt_RetriesOnlyAfterProof()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextFulfillCode = PurchaseOrderFulfillmentProtocol.CodeUnknown;
            var dispatcher = fixture.CreateDispatcher();
            await dispatcher.DispatchDueAsync("send");
            fixture.GameServer.QueryResult = new PurchaseOrderFulfillAcknowledgement
            {
                SchemaVersion = 1, Code = PurchaseOrderFulfillmentProtocol.CodeRejected,
                Final = true, Granted = false, FulfillmentKey = order.FulfillmentKey,
                GrantDigest = order.GrantDigest, OrderId = order.OrderId
            };
            fixture.Clock.AdvanceSeconds(5);
            await dispatcher.DispatchDueAsync("check");
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCalls);
            var retry = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Pending, retry.State);
            Assert.Equal(1, retry.AttemptCount);
            fixture.Clock.AdvanceSeconds(5);
            await dispatcher.DispatchDueAsync("retry");
            Assert.Equal(2, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
        }
    }

    [Fact]
    public async Task ExplicitFailure_UsesThreeRetriesAndOneFulfillmentKey()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var dispatcher = fixture.CreateDispatcher();
            // 首投后只在 5、30、120 秒重试。600 秒是转人工后的观察窗口。
            var attempts = 0;
            foreach (var delay in new[] { 5, 30, 120, 600 })
            {
                fixture.GameServer.NextFulfillCode = PurchaseOrderFulfillmentProtocol.CodeRejected;
                await dispatcher.DispatchDueAsync("worker-a");
                var intent = await fixture.IntentAsync(order);
                Assert.Equal(order.FulfillmentKey, intent.FulfillmentKey);
                attempts++;
                Assert.Equal(attempts, fixture.GameServer.FulfillCalls);
                Assert.Equal(attempts, intent.AttemptCount);
                Assert.Equal(attempts == 4 ? PurchaseOrderDeliveryState.Review : PurchaseOrderDeliveryState.Pending, intent.State);
                Assert.Equal(fixture.Clock.UnixSeconds + delay, intent.NextAttemptAt);
                fixture.Clock.AdvanceSeconds(delay);
            }
            Assert.Equal(0, await dispatcher.DispatchDueAsync("worker-b"));
            Assert.Equal(4, fixture.GameServer.FulfillCalls);
            Assert.Equal("retry-exhausted", (await fixture.IntentAsync(order)).LastErrorCode);
            var ledger = await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().SingleAsync();
            Assert.Equal(order.FulfillmentKey, ledger.IdempotencyKey);
            Assert.Equal(FulfillmentStatusEnum.Failed, ledger.Status);
            Assert.Equal(order.Id, ledger.OrderId);
        }
    }

    [Theory]
    [InlineData(PurchaseOrderFulfillmentProtocol.CodeNeedsReview, "rejected")]
    public async Task RejectedOrNeedsReview_MovesToReview_WithoutSettlement(int code, string expectedError)
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextFulfillCode = code;

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");
            fixture.Clock.AdvanceSeconds(4000);
            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            Assert.Equal(expectedError, intent.LastErrorCode);
            var reloaded = await fixture.ReloadAsync(order);
            Assert.Equal(PurchaseOrderPaymentState.Paid, reloaded.PaymentState);
            Assert.Equal(PurchaseOrderDeliveryState.Review, reloaded.DeliveryState);
            Assert.Null(reloaded.ReceiptId);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
        }
    }

    [Fact]
    public async Task MismatchedAck_IsNotSettled()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.TamperNextAckOrderId = true;

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            var reloaded = await fixture.ReloadAsync(order);
            Assert.NotEqual(PurchaseOrderDeliveryState.Settled, reloaded.DeliveryState);
            Assert.Null(reloaded.ReceiptId);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task TamperedBody_IsRejectedByGameServerSignature_AndNeverSettled()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var tampering = new TamperingHandler(fixture.GameServer);
            var dispatcher = new PurchaseOrderFulfillmentDispatcher(fixture.Db.MainDb,
                new PurchaseOrderFulfillmentClient(new ClientApiTestHttpClientFactory(tampering), fixture.Options, fixture.Clock), fixture.Options, fixture.Clock);

            await dispatcher.DispatchDueAsync("worker-a");

            Assert.Equal(1, fixture.GameServer.RejectedCalls);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            Assert.Equal(PurchaseOrderDeliveryState.Review, (await fixture.IntentAsync(order)).State);
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task RefundRequestedBeforeDispatch_FreezesIntent_NothingSent()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var refunds = new PurchaseOrderRefundService(fixture.Db.MainDb, fixture.Clock);

            Assert.True(await refunds.RequestAsync(fixture.ApplicationId, order.OrderId));
            Assert.False(await refunds.RequestAsync(fixture.ApplicationId, order.OrderId));
            Assert.Equal(0, await fixture.CreateDispatcher().DispatchDueAsync("worker-a"));

            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            Assert.Equal("refund-freeze", intent.LastErrorCode);
            Assert.Equal(PurchaseOrderRefundState.Requested, (await fixture.ReloadAsync(order)).RefundState);
            Assert.Equal(OrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(order)).Status);
            Assert.Equal(0, fixture.GameServer.FulfillCalls);

            Assert.True(await refunds.ConfirmAsync(fixture.ApplicationId, order.OrderId));
            Assert.Equal(PurchaseOrderRefundState.Confirmed, (await fixture.ReloadAsync(order)).RefundState);
        }
    }

    [Fact]
    public async Task ConfirmedRefundAfterSettlement_PreservesReceipt_AndNeverRedispatches()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var dispatcher = fixture.CreateDispatcher();
            Assert.Equal(1, await dispatcher.DispatchDueAsync("first"));
            var settled = await fixture.ReloadAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Settled, settled.DeliveryState);
            Assert.False(string.IsNullOrWhiteSpace(settled.ReceiptId));
            var refunds = new PurchaseOrderRefundService(fixture.Db.MainDb, fixture.Clock);
            Assert.True(await refunds.RequestAsync(fixture.ApplicationId, order.OrderId));
            Assert.True(await refunds.ConfirmAsync(fixture.ApplicationId, order.OrderId));
            Assert.False(await refunds.ConfirmAsync(fixture.ApplicationId, order.OrderId));
            Assert.False(await refunds.RequestAsync(fixture.ApplicationId, order.OrderId));
            Assert.Equal(0, await dispatcher.DispatchDueAsync("after-refund"));
            var final = await fixture.ReloadAsync(order);
            Assert.Equal(PurchaseOrderRefundState.Confirmed, final.RefundState);
            Assert.Equal(OrderStatusEnum.Refunded, final.Status);
            Assert.Equal(settled.ReceiptId, final.ReceiptId);
            Assert.Equal(settled.EntitlementRevision, final.EntitlementRevision);
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task LeaseHeldByAnotherWorker_IsSkipped_AndExpiredLeaseIsTakenOver()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var intent = await fixture.IntentAsync(order);
            await fixture.Db.MainDb.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity { LeaseOwner = "crashed", LeaseUntil = fixture.Clock.UnixSeconds + 60 })
                .Where(row => row.Id == intent.Id).ExecuteCommandAsync();

            Assert.Equal(0, await fixture.CreateDispatcher("worker-b").DispatchDueAsync("worker-b"));
            Assert.Equal(0, fixture.GameServer.FulfillCalls);

            fixture.Clock.AdvanceSeconds(61);
            Assert.Equal(1, await fixture.CreateDispatcher("worker-b").DispatchDueAsync("worker-b"));
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
            Assert.Equal(1, fixture.GameServer.FulfillCalls);
        }
    }

    [Fact]
    public async Task OverdueIntent_MovesToReviewAfterThreshold()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            fixture.Options.FulfillmentReviewAfterSeconds = 100;
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.NextFulfillCode = PurchaseOrderFulfillmentProtocol.CodeUnknown;
            var dispatcher = fixture.CreateDispatcher();

            await dispatcher.DispatchDueAsync("worker-a");
            fixture.Clock.AdvanceSeconds(101);
            fixture.GameServer.NextFulfillCode = PurchaseOrderFulfillmentProtocol.CodeUnknown;
            await dispatcher.DispatchDueAsync("worker-a");

            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            Assert.Equal("overdue", intent.LastErrorCode);
        }
    }

    [Fact]
    public async Task MissingSigningTarget_MovesToReview_WithoutSending()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            fixture.Options.FulfillmentTargets.Clear();
            var order = await fixture.CreatePaidOrderAsync();

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            Assert.Equal("no-signing-target", intent.LastErrorCode);
            Assert.Equal(0, fixture.GameServer.FulfillCalls);
        }
    }

    [Fact]
    public async Task KeyRotation_NewKidSignsAndGameServerAcceptsEitherKid()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync(kid: "kid-old"))
        {
            var rotated = PurchaseOrderFulfillmentCryptography.CreateKeyPair();
            fixture.GameServer.PublicKeysByKid["kid-new"] = rotated.PublicKeyPem;
            fixture.Options.FulfillmentTargets[0].Kid = "kid-new";
            fixture.Options.FulfillmentTargets[0].PrivateKeyPem = rotated.PrivateKeyPem;
            var order = await fixture.CreatePaidOrderAsync();

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
            Assert.Equal(0, fixture.GameServer.RejectedCalls);
        }
    }

    [Fact]
    public async Task StaleTimestamp_IsRejectedByGameServer()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync(skewSeconds: 30))
        {
            var order = await fixture.CreatePaidOrderAsync();
            // 游戏服时钟比 Admin 快 5 分钟：Admin 刚签发的时间戳在接收方已超出 ±30 秒窗口。
            fixture.GameServer.ClockOffsetSeconds = 300;

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");

            Assert.Equal(1, fixture.GameServer.FulfillCalls);
            Assert.Equal(1, fixture.GameServer.RejectedCalls);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            var intent = await fixture.IntentAsync(order);
            Assert.Equal(PurchaseOrderDeliveryState.Review, intent.State);
            Assert.Equal("rejected", intent.LastErrorCode);
        }
    }

    [Fact]
    public async Task Reconciliation_RebuildsMissingIntent_WithOriginalKey_AndDispatches()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            var intent = await fixture.IntentAsync(order);
            await fixture.Db.MainDb.Deleteable<GamePurchaseOrderFulfillmentEntity>().Where(row => row.Id == intent.Id).ExecuteCommandAsync();
            var reconciliation = new PurchaseOrderReconciliationService(fixture.Db.MainDb, fixture.CreatePaymentService(), fixture.CreateDispatcher(), fixture.Clock);

            Assert.Equal(1, await reconciliation.RepairMissingIntentsAsync());
            Assert.Equal(0, await reconciliation.RepairMissingIntentsAsync());
            var rebuilt = await fixture.IntentAsync(order);
            Assert.Equal(intent.FulfillmentKey, rebuilt.FulfillmentKey);
            Assert.NotEqual(intent.EventId, rebuilt.EventId);

            await fixture.CreateDispatcher().DispatchDueAsync("worker-a");
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
        }
    }

    [Fact]
    public async Task Reconciliation_ReportsOverdue_AndForcesUnknownReceiptCheck()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            var dispatcher = fixture.CreateDispatcher();
            await dispatcher.DispatchDueAsync("worker-a");
            var reconciliation = new PurchaseOrderReconciliationService(fixture.Db.MainDb, fixture.CreatePaymentService(), dispatcher, fixture.Clock);

            Assert.Empty(await reconciliation.FindOverdueAsync(3600));
            fixture.Clock.AdvanceSeconds(3601);
            Assert.Single(await reconciliation.FindOverdueAsync(3600));

            Assert.Equal(1, await reconciliation.ReconcileUnknownReceiptsAsync("worker-b"));
            Assert.Equal(PurchaseOrderDeliveryState.Settled, (await fixture.IntentAsync(order)).State);
        }
    }

    [Fact]
    public async Task LegacyEntries_AreClosedForContractApplication_AndOpenOtherwise()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var controller = new GameFrameX.Client.Api.GameUserPay.GameUserPayController(
                fixture.Db.Repository<GameOrderEntity>(), FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60), new NoReceiptVerifier());
            PlayerBusinessTestContext.Attach(controller, fixture.Db, PurchaseOrderTestContext.UserId, packageId: CommerceTestContext.PackageId);
            fixture.Db.SeedPackage(CommerceTestContext.PackageId, "legacy-entry");
            var create = new GameFrameX.Client.Api.GameUserPay.Dto.GameUserPayCreateRequest { UserId = PurchaseOrderTestContext.UserId, PackageId = CommerceTestContext.PackageId, Sku = "sku.gold", Amount = 990 };

            var closed = ClientApiResultReader.Read(await controller.Create(create));
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(closed));
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderEntity>().CountAsync());

            await fixture.Db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>()
                .SetColumns(row => row.IsContractEnabled == false)
                .Where(row => row.Id == 910001).ExecuteCommandAsync();
            Assert.True(await PurchaseOrderLegacyGuard.BlocksLegacyAsync(fixture.Db.MainDb, fixture.ApplicationId));
            var paused = ClientApiResultReader.Read(await controller.Create(create));
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(paused));
            Assert.False(await PurchaseOrderLegacyGuard.BlocksLegacyAsync(fixture.Db.MainDb, 8_000_000_002));
            Assert.Equal(0, await fixture.Db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    /// <summary>在签名之后篡改请求体，验证接收方按原始字节验签。</summary>
    private sealed class TamperingHandler : HttpMessageHandler
    {
        private readonly FakeGameServerHandler _inner;

        public TamperingHandler(FakeGameServerHandler inner)
        {
            _inner = inner;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // 篡改包装内解码后的通知字节（金额 12800 → 1）再重新包装：签名覆盖的是解码后的通知字节，必须被接收方拒绝。
            var wrapper = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(cancellationToken));
            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(wrapper.RootElement.GetProperty("payload").GetString()!));
            var tampered = Encoding.UTF8.GetBytes(payload.Replace("\"amountMinor\":12800", "\"amountMinor\":1"));
            request.Content = new ByteArrayContent(PurchaseOrderFulfillmentProtocol.Serialize(new Dictionary<string, string> { ["payload"] = Convert.ToBase64String(tampered) }));
            return await _inner.SendForTestAsync(request, cancellationToken);
        }
    }

    private sealed class NoReceiptVerifier : GameFrameX.Client.Api.Services.PayVerification.IPayReceiptVerifier
    {
        public Task<GameFrameX.Client.Api.Services.PayVerification.GamePayVerifyResponse> VerifyAsync(GameOrderEntity order,
            GameFrameX.Client.Api.GameUserPay.Dto.GameUserPayVerifyRequest request)
        {
            throw new NotSupportedException();
        }
    }
}
