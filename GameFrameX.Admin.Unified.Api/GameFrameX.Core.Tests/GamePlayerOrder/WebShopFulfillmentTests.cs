using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

/// <summary>
/// 网页商城订单在统一发货账本上的履约：回调 → 统一支付确认事务核心 → 账本行 → 投递器。以假游戏服（可切换按键去重 / 无去重）+ PostgreSQL +
/// 可控时钟观察账本行状态、订单状态、角色累充与游戏服发放次数；场景与内购一侧（<see cref="GamePlayerOrderFulfillmentDispatcherTests"/> /
/// <see cref="FulfillmentRedeliveryTests"/>）各覆盖一遍。2026-12-28 返修：结果不明的行只核对不重投。
/// </summary>
public sealed class WebShopFulfillmentTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoundFive_WebShopDifferentReceiptFromSameSecondCannotUnlock(bool deduplicate)
    {
        using (var fixture = await Fixture.CreateAsync(deduplicate))
        {
            var order = await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db);
            var server = fixture.GameServer;
            server.DropNextAckAfterPersist = true;
            await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(order.OrderId));
            var ledger = await fixture.LedgerAsync();
            server.NextNotGrantedFinal = true;
            await fixture.Dispatcher.ReconcileAsync(ledger.Id, "same");
            await fixture.Dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(1, server.GrantCalls);
            fixture.Clock.AdvanceSeconds(1);
            server.NextNotGrantedFinal = true;
            await fixture.Dispatcher.ReconcileAsync(ledger.Id, "later");
            await fixture.Dispatcher.RetryManuallyAsync(ledger.Id);
            server.NextNotGrantedFinal = true;
            server.NegativeReceiptId = "different";
            await fixture.Dispatcher.ReconcileAsync(ledger.Id, "replay");
            await fixture.Dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal((1, 1), (server.GrantCalls, server.GrantsDelivered));
            Assert.Equal(ledger.IdempotencyKey, Assert.Single(server.SeenKeys.Distinct()));
            Assert.Equal(FulfillmentReasons.OutcomeUnknown, (await fixture.LedgerAsync()).FailureReason);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyFinalNegativeReceipt_NeverUnlocksRedelivery(bool deduplicate)
    {
        using var fixture = await Fixture.CreateAsync(deduplicate);
        var order = await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db);
        var server = fixture.GameServer;
        var dispatcher = fixture.Dispatcher;
        server.FailNext();
        await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(order.OrderId));
        var ledger = await fixture.LedgerAsync();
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
        server.NegativeCommittedAt = fixture.Clock.UnixSeconds - 1;
        server.NextNotGrantedFinal = true;
        await dispatcher.ReconcileAsync(ledger.Id, "stale");
        await dispatcher.RetryManuallyAsync(ledger.Id);
        Assert.Equal(1, server.GrantCalls);
        fixture.Clock.AdvanceSeconds(1);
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
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
    }

    [Theory]
    [InlineData("Apple", "CNY", "1.00")]
    [InlineData("网页支付", "CNY", "1.009")]
    [InlineData("网页支付", "", "1.00")]
    [InlineData("网页支付", "USD", "1.00")]
    public async Task InvalidPayment_NoClaimOrDelivery(string channel, string currency, string amount)
    {
        using var fixture = await Fixture.CreateAsync(false);
        var seed = await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db, currency: currency);
        await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>()
            .SetColumns(row => new GamePlayerOrderEntity { PayChannel = channel, Amount = 100 })
            .Where(row => row.OrderId == seed.OrderId).ExecuteCommandAsync();
        var request = WebShopTestContext.SignedNotify(seed.OrderId, decimal.Parse(amount, global::System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(request))));
        Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await fixture.OrderAsync(seed.OrderId)).Status);
        Assert.Empty(await fixture.TransactionsAsync(seed.OrderId));
        Assert.Equal(0, fixture.GameServer.GrantCalls);
        if (currency.Length == 0)
        {
            var ledger = Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.CurrencyMissing, ledger.FailureReason);
        }
        else
        {
            Assert.Empty(await fixture.LedgersAsync());
        }
    }

    /// <summary>
    /// b. 重复回调与并发回调：同一屏障放行两次，不重复发货、不重复累充、只有一条账本行与一条已确认流水。
    /// 第一个回调在游戏服发放（租约持有中）后由屏障放行第二个回调；第二个只能等待持有者结果，随后按已入账回放。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentCallbacks_SettleOnce_WithSingleLedgerRowAndRecharge(bool dedup)
    {
        var fixture = await Fixture.CreateAsync(dedup);
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            var firstInGrant = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.GameServer.AfterGrant = async () =>
            {
                firstInGrant.TrySetResult();
                await Task.Delay(300);
            };
            var controllers = Fixture.Controllers(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Dispatcher, 2);
            var request = WebShopTestContext.SignedNotify(orderId);

            var winner = FulfillmentTestDatabase.SeparateRequestAsync(() => controllers[0].NotifyWebShop(request));
            await firstInGrant.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var loser = FulfillmentTestDatabase.SeparateRequestAsync(() => controllers[1].NotifyWebShop(request));
            var results = new[] { ClientApiResultReader.Read(await winner), ClientApiResultReader.Read(await loser) };

            Assert.All(results, root => Assert.Equal(0, ClientApiResultReader.Code(root)));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            Assert.Equal(0, fixture.GameServer.QueryCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.PlayerAsync()).AllRecharge);
            var ledger = Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.Db.TestApplication.Id, orderId), ledger.IdempotencyKey);
            Assert.Equal(new[] { ledger.IdempotencyKey }, fixture.GameServer.SeenKeys.Distinct().ToArray());
            Assert.Equal(ChannelTransactionResult.Confirmed, Assert.Single(await fixture.TransactionsAsync(orderId)).Result);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// d. 发送前失败：退避重投三次（5 / 30 / 120 秒）后转人工 not-sent-exhausted，AttemptCount 与 NextRetryAt 符合 FulfillmentOptions；
    /// 回调本身应答成功；人工补发复位原意图恰再投一次。
    /// </summary>
    [Fact]
    public async Task PreSendFailure_BacksOffThreeTimes_ThenReviews_AndManualResendSettlesOnce()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            var pending = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, pending.Status);
            Assert.Equal(FulfillmentReasons.NotSent, pending.FailureReason);
            Assert.Equal(1, pending.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, pending.NextRetryAt);
            Assert.Equal(FulfillmentOutcome.NotDue, (await fixture.Dispatcher.DeliverAsync(await fixture.OrderIdOf(orderId))).Outcome);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));

            foreach (var backoff in new[] { 30, 120, 0 })
            {
                fixture.Clock.AdvanceSeconds(fixture.Options.BackoffFor((await fixture.LedgerAsync()).AttemptCount));
                fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
                Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
                if (backoff > 0)
                {
                    var row = await fixture.LedgerAsync();
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, row.Status);
                    Assert.Equal(fixture.Clock.UnixSeconds + backoff, row.NextRetryAt);
                }
            }

            var exhausted = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, exhausted.Status);
            Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
            Assert.Equal(4, exhausted.AttemptCount);
            Assert.Null(exhausted.NextRetryAt);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.PlayerAsync()).AllRecharge);
            Assert.Equal(0, fixture.GameServer.GrantsDelivered);

            // e. 人工补发：投递次数不清零，只换取一次投递；再次入账后对已成功行幂等。
            fixture.GameServer.NextBusinessCode = null;
            Assert.True((await fixture.Dispatcher.RetryManuallyAsync(exhausted.Id)).IsSettled);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(5, (await fixture.LedgerAsync()).AttemptCount);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.PlayerAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            var replay = await fixture.Dispatcher.RetryManuallyAsync(exhausted.Id);
            Assert.Equal(FulfillmentOutcome.Settled, replay.Outcome);
            Assert.Equal(5, fixture.GameServer.GrantCalls);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Single(await fixture.LedgersAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// a / d. 应答丢失只核对不重投：游戏服已持久发放但回执丢失，后台按键核对后结算，游戏服恰一发放；结果不明期间重发被拒。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostAck_QueriesReceiptAndSettles_WithoutRedelivery(bool dedup)
    {
        var fixture = await Fixture.CreateAsync(dedup);
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.DropNextAckAfterPersist = true;

            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            var awaiting = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
            Assert.Equal(FulfillmentReasons.ReceiptUnconfirmed, awaiting.FailureReason);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);

            // 结果不明期间的重复通知：回调成功，不新增账本行、不重投；重发入口被拒。
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)))));
            Assert.Equal(FulfillmentOutcome.Review, (await fixture.Dispatcher.RetryManuallyAsync(awaiting.Id)).Outcome);
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));

            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.PlayerAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Single(await fixture.LedgersAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// 区服离线（请求未达游戏服，传输失败）：回调成功、账本 AwaitingReceipt 零发放；重复通知不产生第二条账本行；
    /// 超过 ReviewAfterSeconds 转 overdue 后重发被拒，人工核对查无记录仍保持 overdue——在真实游戏服提供回执查询（FUL-DERIVE-05）前，
    /// 账本无法证明请求从未到达，这类行只能核对，不会自动或人工再投。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AreaOffline_NeverRedelivers_OverdueRowOnlyReconciles(bool dedup)
    {
        var fixture = await Fixture.CreateAsync(dedup);
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.FailNext();
            var first = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(first));
            var awaiting = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
            Assert.Equal(0, fixture.GameServer.GrantsDelivered);
            Assert.Empty(fixture.GameServer.SeenItems);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.PlayerAsync()).AllRecharge);

            var second = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));
            Assert.Equal(0, ClientApiResultReader.Code(second));
            Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(0, fixture.GameServer.QueryCalls);

            fixture.Clock.AdvanceSeconds(fixture.Options.ReviewAfterSeconds + 1);
            fixture.GameServer.NextNotFinal = true;
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
            var overdue = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, overdue.Status);
            Assert.Equal(FulfillmentReasons.Overdue, overdue.FailureReason);
            Assert.Equal(FulfillmentReasons.Disposition.ReconcileOnly, FulfillmentReasons.Classify(overdue));
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(0, fixture.GameServer.GrantsDelivered);

            // 重发被拒；人工核对只查回执，查无记录时还原为 overdue，零发放。
            var refused = await fixture.Dispatcher.RetryManuallyAsync(overdue.Id);
            Assert.Equal(FulfillmentOutcome.Review, refused.Outcome);
            Assert.Contains("只能核对", refused.Message, StringComparison.Ordinal);
            fixture.GameServer.NextNotFinal = true;
            Assert.Equal(FulfillmentOutcome.Review, (await fixture.Dispatcher.ReconcileAsync(overdue.Id, "operator")).Outcome);
            var restored = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, restored.Status);
            Assert.Equal(FulfillmentReasons.Overdue, restored.FailureReason);
            Assert.Equal(0, fixture.GameServer.GrantsDelivered);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.PlayerAsync()).AllRecharge);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// 协调者条件：支付确认后角色缺失或区服不一致，转 Review("target-invalid") 零发放；回调已应答成功，订单留在未发货等人工处理。
    /// </summary>
    [Theory]
    [InlineData("player-deleted")]
    [InlineData("player-moved")]
    public async Task TargetInvalidAfterConfirmation_ReviewsWithoutDelivery(string mismatch)
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)))));
            if (mismatch == "player-deleted")
            {
                await fixture.Db.MainDb.Updateable<GamePlayerEntity>().SetColumns(player => player.IsDeleted == true).Where(player => player.Id == 3001).ExecuteCommandAsync();
            }
            else
            {
                await fixture.Db.MainDb.Updateable<GamePlayerEntity>().SetColumns(player => player.AreaId == 9999).Where(player => player.Id == 3001).ExecuteCommandAsync();
            }

            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));

            var ledger = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.TargetInvalid, ledger.FailureReason);
            Assert.Equal(1, ledger.AttemptCount);
            Assert.Equal(0, fixture.GameServer.GrantsDelivered);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.PlayerAsync()).AllRecharge);
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>c. 未支付不发货：没有意图，没有投递（非成功交易通知）。</summary>
    [Fact]
    public async Task UnpaidNotification_CreatesNoIntentAndNoDelivery()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;

            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId, tradeStatus: "WAIT_BUYER_PAY")));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            Assert.Empty(await fixture.LedgersAsync());
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            // 对账补建只看已付订单：未付款订单不会被补建意图
            Assert.Equal(0, await new GamePlayerOrderFulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>e. 后台补发：认领后内联投递未发生的意图由 DispatchDueAsync 领取并成功；对账补建不再排除网页商城订单。</summary>
    [Fact]
    public async Task WorkerClaimsDueIntent_AndReconciliationRebuildsMissingIntent_WithZeroSecondGrant()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            // 模拟认领方在意图占位前中断：订单已付款未发货、没有任何账本行，由对账补建
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(order => new GamePlayerOrderEntity { Status = GamePlayerOrderStatusEnum.NotShipped, ProviderTransactionId = "provider-" + orderId })
                .Where(order => order.OrderId == orderId).ExecuteCommandAsync();

            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(1, await new GamePlayerOrderFulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
            var ledger = await fixture.LedgerAsync();
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, ledger.Status);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.Db.TestApplication.Id, orderId), ledger.IdempotencyKey);

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.PlayerAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.GrantsDelivered);
            Assert.Equal(0, await new GamePlayerOrderFulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
            Assert.Single(await fixture.LedgersAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// ③ 旧快照：并入前预创建的订单把商品主键（如 941500777）写在 RewardsItem.Id 且没有建单方摘要。
    /// 支付照常确认并入账，但投递器辨识不出道具标识语义，转 Review(grant-spec-unverified)，不发出任何道具标识。
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task LegacySnapshot_ReviewsGrantSpecUnverified_WithoutDelivery(bool dedup, bool matchingDigest)
    {
        var fixture = await Fixture.CreateAsync(dedup);
        try
        {
            var legacy = JsonHelper.Serialize(new GamePlayerOrderRewardSnapshot
            {
                PlayerId = 3001, ProductId = "5001", Amount = 650, IsNeedPay = true,
                RewardsItem = new List<PropertyItemResponse> { new() { Id = 941500777, ItemId = 941500777, Count = 2 } }
            });
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db, verified: false)).OrderId;
            var digest = matchingDigest ? FulfillmentItems.Sha256Hex(legacy) : string.Empty;
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(order => new GamePlayerOrderEntity { Content = legacy, GrantDigest = digest })
                .Where(order => order.OrderId == orderId).ExecuteCommandAsync();

            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            var order = await fixture.OrderAsync(orderId);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, order.Status);
            Assert.Equal("provider-" + orderId, order.ProviderTransactionId);
            var ledger = Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.GrantSpecUnverified, ledger.FailureReason);
            Assert.Equal("[]", ledger.ItemsJson);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Empty(fixture.GameServer.SeenItems);
            Assert.Equal(0, (await fixture.PlayerAsync()).AllRecharge);
        }
        finally
        {
            fixture.Dispose();
        }
    }


    /// <summary>网页商城履约夹具：可控时钟、投递配置、假游戏服（可切换按键去重）与账本表；回调内联投递与后台领取共用同一投递器。</summary>
    internal sealed class Fixture : IDisposable
    {
        private Fixture()
        {
        }

        public ClientApiTestDb Db { get; } = ClientApiTestDb.CreatePostgres();

        public MutableTimeProvider Clock { get; } = new(1_800_000_000);

        public FulfillmentOptions Options { get; private set; } = null!;

        public FakeGameServerHandler GameServer { get; private set; } = null!;

        public GamePlayerOrderFulfillmentIntentService Intents { get; private set; } = null!;

        public GamePlayerOrderFulfillmentDispatcher Dispatcher { get; private set; } = null!;

        public GameWebShopController Controller { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync(bool deduplicateByKey = true)
        {
            var fixture = new Fixture { Options = new FulfillmentOptions { RetrySeconds = new[] { 5, 30, 120 }, ReviewAfterSeconds = 600, LeaseSeconds = 60 } };
            fixture.Db.SeedShop();
            fixture.GameServer = new FakeGameServerHandler(fixture.Clock) { DeduplicateByKey = deduplicateByKey };
            fixture.Intents = new GamePlayerOrderFulfillmentIntentService(fixture.Db.MainDb, fixture.Clock);
            fixture.Dispatcher = WebShopTestContext.CreateDispatcher(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Options);
            fixture.Controller = Controllers(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Dispatcher, 1)[0];
            await Task.CompletedTask;
            return fixture;
        }

        /// <summary>同一账本、投递器与游戏服上的多个控制器实例，用于并发回调。</summary>
        public static GameWebShopController[] Controllers(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, GamePlayerOrderFulfillmentIntentService intents, GamePlayerOrderFulfillmentDispatcher dispatcher, int count)
        {
            return Enumerable.Range(0, count).Select(_ => WebShopTestContext.CreateController(db, handler, clock, intents, dispatcher)).ToArray();
        }

        public async Task<long> OrderIdOf(string publicOrderId)
        {
            return (await Db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(order => order.OrderId == publicOrderId)).Id;
        }

        public Task<GamePlayerOrderEntity> OrderAsync(string publicOrderId)
        {
            return Db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(order => order.OrderId == publicOrderId);
        }

        /// <summary>角色行绕过软删过滤器读取：角色被软删除后仍要确认累充未变。</summary>
        public Task<GamePlayerEntity> PlayerAsync()
        {
            return Db.MainDb.Queryable<GamePlayerEntity>().ClearFilter().SingleAsync(player => player.Id == 3001);
        }

        public Task<GamePlayerOrderFulfillmentEntity> LedgerAsync()
        {
            return Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync(row => row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase);
        }

        public Task<List<GamePlayerOrderFulfillmentEntity>> LedgersAsync()
        {
            return Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync();
        }

        public Task<List<GamePlayerOrderChannelTransactionEntity>> TransactionsAsync(string publicOrderId)
        {
            return Db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().Where(row => row.OutTradeNo == publicOrderId).ToListAsync();
        }

        public void Dispose()
        {
            Db.Dispose();
        }
    }
}