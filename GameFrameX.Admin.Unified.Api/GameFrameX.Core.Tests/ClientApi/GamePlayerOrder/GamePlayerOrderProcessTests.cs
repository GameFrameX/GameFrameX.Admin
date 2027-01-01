using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Core.Tests.GamePlayerOrder;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 同一账本、两个独立投递节点和同一个游戏服的恢复演练：持有者在领取后、投递前、发放后三个位置失联，
/// 另一节点只能按账本状态接管——已发放的只核对入账，未发放的绝不盲投；并发重放通知只结算一次。
/// </summary>
public sealed class GamePlayerOrderProcessTests
{
    [Fact]
    public Task TwoNodes_SettleEachOrderExactlyOnce_UnderConcurrentDispatch()
    {
        return ExerciseAsync("normal");
    }

    [Theory]
    [InlineData("lost-after-claim")]
    [InlineData("lost-before-send")]
    [InlineData("lost-after-grant")]
    public Task HolderLostAtAnyPoint_NeverCausesSecondGrant(string fault)
    {
        return ExerciseAsync(fault);
    }

    private static async Task ExerciseAsync(string fault)
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var survivor = NewNode(fixture);
            var paid = await fixture.CreatePaidOrderAsync();
            var keyOf = await fixture.LedgerAsync(paid);
            var key = keyOf.IdempotencyKey;

            switch (fault)
            {
                case "lost-after-claim":
                    // 持有者已领取租约但请求尚未到达游戏服即失联：租约有效期内另一节点不能接管，到期后只核对不重投。
                    await fixture.Db.MainDb.Updateable<GamePlayerOrderFulfillmentEntity>()
                        .SetColumns(row => new GamePlayerOrderFulfillmentEntity { Status = GamePlayerOrderFulfillmentStatusEnum.InFlight, LeaseOwner = "lost-node", LeaseUntil = fixture.Clock.UnixSeconds + 60, AttemptCount = 1, FirstAttemptAt = fixture.Clock.UnixSeconds })
                        .Where(row => row.Id == keyOf.Id).ExecuteCommandAsync();
                    Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
                    fixture.Clock.AdvanceSeconds(61);
                    Assert.Equal(1, await survivor.DispatchDueAsync("node-b"));
                    Assert.Equal(0, fixture.GameServer.GrantCalls);
                    Assert.Equal(1, fixture.GameServer.QueryCalls);
                    var unknown = await fixture.LedgerAsync(paid);
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, unknown.Status);
                    Assert.Equal(1, unknown.AttemptCount);
                    break;
                case "lost-before-send":
                    // 请求在游戏服处理前断开：结果未知，任何节点都只能核对。
                    fixture.GameServer.FailNext();
                    Assert.Equal(FulfillmentOutcome.Retry, (await fixture.Dispatcher.DeliverAsync(paid.Id)).Outcome);
                    fixture.Clock.AdvanceSeconds(5);
                    Assert.Equal(1, await survivor.DispatchDueAsync("node-b"));
                    Assert.Equal(1, fixture.GameServer.GrantCalls);
                    Assert.Equal(1, fixture.GameServer.QueryCalls);
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await fixture.LedgerAsync(paid)).Status);
                    break;
                default:
                    // 游戏服已持久回执但应答丢失：另一节点接管后按键核对入账，不产生第二笔发放。
                    fixture.GameServer.DropNextAckAfterPersist = true;
                    Assert.Equal(FulfillmentOutcome.Retry, (await fixture.Dispatcher.DeliverAsync(paid.Id)).Outcome);
                    fixture.Clock.AdvanceSeconds(5);
                    Assert.Equal(1, await survivor.DispatchDueAsync("node-b"));
                    Assert.Equal(1, fixture.GameServer.GrantCalls);
                    Assert.Equal(1, fixture.GameServer.QueryCalls);
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(paid)).Status);
                    Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(paid)).Status);
                    break;
            }

            // 第二笔已付订单在故障演练之后创建，否则会被 survivor 的到期扫描一并投递，干扰各故障位置的调用计数。
            var currency = await CreatePaidAsync(fixture, 600, "100001");

            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(currency)).Status);
            var currencyLedger = await fixture.LedgerAsync(currency);
            var nodes = new[] { fixture.Dispatcher, survivor };
            var calls = Enumerable.Range(0, 20).Select(i => FulfillmentTestDatabase.SeparateRequestAsync(() => nodes[i % 2].DispatchAsync(currencyLedger.Id, i % 2 == 0 ? "node-a" : "node-b"))).ToArray();
            var results = await Task.WhenAll(calls);

            // 赢家结算一次；其余并发调用要么在赢家落定后读到成功行按幂等回放已入账，要么因租约被占用而忙，绝不第二次发放。
            Assert.All(results, result => Assert.True(result.IsSettled || result.Outcome == FulfillmentOutcome.Busy));
            var settledCurrency = await fixture.LedgerAsync(currency);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, settledCurrency.Status);
            Assert.Equal(1, settledCurrency.AttemptCount);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(currency)).Status);
            // 每笔已结算的账本行对应游戏服恰一张回执；应答丢失或传输失败后未结算的行不对应任何回执。
            Assert.Equal(await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync(row => row.Status == GamePlayerOrderFulfillmentStatusEnum.Success),
                fixture.GameServer.ReceiptCount);
            Assert.Equal(1, fixture.GameServer.SeenKeys.Count(seen => seen == currencyLedger.IdempotencyKey));
            foreach (var ledger in new[] { settledCurrency, await fixture.LedgerAsync(paid) })
            {
                if (ledger.Status == GamePlayerOrderFulfillmentStatusEnum.Success)
                {
                    var receipt = Assert.Single(fixture.GameServer.Receipts, pair => pair.Key == ledger.IdempotencyKey).Value;
                    Assert.Equal(receipt.ReceiptId, ledger.ReceiptId);
                    Assert.Equal(receipt.CommittedAt, ledger.CommittedAt);
                }
            }

            // 并发重放支付通知：重复交易只返回重复，不新建账本行，也不再触发发放。
            var grants = fixture.GameServer.GrantCalls;
            var replays = Enumerable.Range(0, 20).Select(i => FulfillmentTestDatabase.SeparateRequestAsync(() => fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox,
                GamePlayerOrderFulfillmentFixture.Fact(i % 2 == 0 ? paid : currency)))).ToArray();
            Assert.All(await Task.WhenAll(replays), outcome => Assert.Equal(ChannelTransactionResult.Duplicate, outcome.Result));
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("node-a"));
            Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
            Assert.Equal(grants, fixture.GameServer.GrantCalls);
            Assert.Equal(2, await fixture.Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());

            if (fault == "normal")
            {
                await VerifyManualRetryAsync(fixture, survivor);
            }
        }
    }

    /// <summary>独立新单：四次发送前失败转人工后，另一节点人工补发只换取一次投递并沿用原意图键。</summary>
    private static async Task VerifyManualRetryAsync(GamePlayerOrderFulfillmentFixture fixture, GamePlayerOrderFulfillmentDispatcher survivor)
    {
        var manual = await CreatePaidAsync(fixture, 600, "100001");
        var ledger = await fixture.LedgerAsync(manual);
        var before = fixture.GameServer.GrantCalls;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("explicit-rejection"));
            // 发送前失败后的退避为 5 / 30 / 120 秒，推进到下一次允许投递的时刻。
            fixture.Clock.AdvanceSeconds(new[] { 5, 30, 120 }[Math.Min(attempt - 1, 2)]);
        }

        var exhausted = await fixture.LedgerAsync(manual);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, exhausted.Status);
        Assert.Equal(FulfillmentReasons.NotSentExhausted, exhausted.FailureReason);
        Assert.Equal(before + 4, fixture.GameServer.GrantCalls);
        Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
        Assert.Equal(FulfillmentOutcome.Review, (await survivor.DeliverAsync(manual.Id)).Outcome);

        var resent = await survivor.RetryManuallyAsync(exhausted.Id);

        Assert.True(resent.IsSettled);
        var settled = await fixture.LedgerAsync(manual);
        Assert.Equal(exhausted.Id, settled.Id);
        Assert.Equal(ledger.IdempotencyKey, settled.IdempotencyKey);
        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, settled.Status);
        Assert.Equal(5, settled.AttemptCount);
        Assert.Equal(before + 5, fixture.GameServer.GrantCalls);
        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(manual)).Status);
        Assert.Equal(FulfillmentOutcome.Settled, (await survivor.RetryManuallyAsync(settled.Id)).Outcome);
        Assert.Equal(before + 5, fixture.GameServer.GrantCalls);
    }

    private static async Task<GamePlayerOrderEntity> CreatePaidAsync(GamePlayerOrderFulfillmentFixture fixture, long amountMinor, string productId)
    {
        var order = await fixture.CreateOrderAsync(amountMinor, productId);
        await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order, amountMinor));
        return await fixture.ReloadAsync(order);
    }

    private static GamePlayerOrderFulfillmentDispatcher NewNode(GamePlayerOrderFulfillmentFixture fixture)
    {
        return new GamePlayerOrderFulfillmentDispatcher(fixture.Db.MainDb,
            new FulfillmentClient(new ClientApiTestHttpClientFactory(fixture.GameServer), FulfillmentTestOptions.Signed), fixture.Options, fixture.Clock, fixture.Intents);
    }
}