using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 同一账本、两个独立投递节点和同一个游戏服的恢复演练：持有者在领取后、投递前、发放后三个位置失联，
/// 另一节点只能按账本状态接管——已发放的只核对入账，未发放的绝不盲投；并发重放通知只结算一次。
/// </summary>
public sealed class PurchaseOrderProcessTests
{
    [Fact]
    public Task TwoNodes_SettleEachOrderExactlyOnce_UnderConcurrentDispatch() => ExerciseAsync("normal");

    [Theory]
    [InlineData("lost-after-claim")]
    [InlineData("lost-before-send")]
    [InlineData("lost-after-grant")]
    public Task HolderLostAtAnyPoint_NeverCausesSecondGrant(string fault) => ExerciseAsync(fault);

    private static async Task ExerciseAsync(string fault)
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var survivor = NewNode(fixture);
            var paid = await fixture.CreatePaidOrderAsync();
            var currency = await CreatePaidAsync(fixture, 600, "100001");
            var keyOf = await fixture.LedgerAsync(paid);
            var key = keyOf.IdempotencyKey;

            switch (fault)
            {
                case "lost-after-claim":
                    // 持有者已领取租约但请求尚未到达游戏服即失联：租约有效期内另一节点不能接管，到期后只核对不重投。
                    await fixture.Db.MainDb.Updateable<GameOrderFulfillmentEntity>()
                        .SetColumns(row => new GameOrderFulfillmentEntity { Status = FulfillmentStatusEnum.InFlight, LeaseOwner = "lost-node", LeaseUntil = fixture.Clock.UnixSeconds + 60, AttemptCount = 1, FirstAttemptAt = fixture.Clock.UnixSeconds })
                        .Where(row => row.Id == keyOf.Id).ExecuteCommandAsync();
                    Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
                    fixture.Clock.AdvanceSeconds(61);
                    Assert.Equal(1, await survivor.DispatchDueAsync("node-b"));
                    Assert.Equal(0, fixture.GameServer.GrantCalls);
                    Assert.Equal(1, fixture.GameServer.QueryCalls);
                    var unknown = await fixture.LedgerAsync(paid);
                    Assert.Equal(FulfillmentStatusEnum.AwaitingReceipt, unknown.Status);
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
                    Assert.Equal(FulfillmentStatusEnum.AwaitingReceipt, (await fixture.LedgerAsync(paid)).Status);
                    break;
                default:
                    // 游戏服已持久回执但应答丢失：另一节点接管后按键核对入账，不产生第二笔发放。
                    fixture.GameServer.DropNextAckAfterPersist = true;
                    Assert.Equal(FulfillmentOutcome.Retry, (await fixture.Dispatcher.DeliverAsync(paid.Id)).Outcome);
                    fixture.Clock.AdvanceSeconds(5);
                    Assert.Equal(1, await survivor.DispatchDueAsync("node-b"));
                    Assert.Equal(1, fixture.GameServer.GrantCalls);
                    Assert.Equal(1, fixture.GameServer.QueryCalls);
                    Assert.Equal(FulfillmentStatusEnum.Success, (await fixture.LedgerAsync(paid)).Status);
                    Assert.Equal(OrderStatusEnum.Shipped, (await fixture.ReloadAsync(paid)).Status);
                    break;
            }

            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.ReloadAsync(currency)).Status);
            var currencyLedger = await fixture.LedgerAsync(currency);
            var nodes = new[] { fixture.Dispatcher, survivor };
            var calls = Enumerable.Range(0, 20).Select(i => nodes[i % 2].DispatchAsync(currencyLedger.Id, i % 2 == 0 ? "node-a" : "node-b")).ToArray();
            var results = await Task.WhenAll(calls);

            Assert.Single(results.Where(result => result.Outcome == FulfillmentOutcome.Settled));
            Assert.All(results.Where(result => result.Outcome != FulfillmentOutcome.Settled), result => Assert.Equal(FulfillmentOutcome.Busy, result.Outcome));
            var settledCurrency = await fixture.LedgerAsync(currency);
            Assert.Equal(FulfillmentStatusEnum.Success, settledCurrency.Status);
            Assert.Equal(1, settledCurrency.AttemptCount);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.ReloadAsync(currency)).Status);
            Assert.Equal(fixture.GameServer.GrantCalls, fixture.GameServer.ReceiptCount);
            Assert.Equal(1, fixture.GameServer.SeenKeys.Count(seen => seen == currencyLedger.IdempotencyKey));
            foreach (var ledger in new[] { settledCurrency, await fixture.LedgerAsync(paid) })
            {
                if (ledger.Status == FulfillmentStatusEnum.Success)
                {
                    var receipt = Assert.Single(fixture.GameServer.Receipts, pair => pair.Key == ledger.IdempotencyKey).Value;
                    Assert.Equal(receipt.ReceiptId, ledger.ReceiptId);
                    Assert.Equal(receipt.CommittedAt, ledger.CommittedAt);
                }
            }

            // 并发重放支付通知：重复交易只返回重复，不新建账本行，也不再触发发放。
            var grants = fixture.GameServer.GrantCalls;
            var replays = Enumerable.Range(0, 20).Select(i => fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox,
                PurchaseOrderFulfillmentFixture.Fact(i % 2 == 0 ? paid : currency))).ToArray();
            Assert.All(await Task.WhenAll(replays), outcome => Assert.Equal(ChannelTransactionResult.Duplicate, outcome.Result));
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("node-a"));
            Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
            Assert.Equal(grants, fixture.GameServer.GrantCalls);
            Assert.Equal(2, await fixture.Db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());

            if (fault == "normal")
            {
                await VerifyManualRetryAsync(fixture, survivor);
            }
        }
    }

    /// <summary>独立新单：四次明确拒绝转人工后，另一节点人工补发只换取一次投递并沿用原意图键。</summary>
    private static async Task VerifyManualRetryAsync(PurchaseOrderFulfillmentFixture fixture, FulfillmentDispatcher survivor)
    {
        var manual = await CreatePaidAsync(fixture, 1800, "100300");
        var ledger = await fixture.LedgerAsync(manual);
        var before = fixture.GameServer.GrantCalls;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            fixture.GameServer.NextBusinessCode = 4001;
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("explicit-rejection"));
            fixture.Clock.AdvanceSeconds(5);
        }
        var exhausted = await fixture.LedgerAsync(manual);
        Assert.Equal(FulfillmentStatusEnum.Review, exhausted.Status);
        Assert.StartsWith("rejected: ", exhausted.FailureReason);
        Assert.Equal(before + 4, fixture.GameServer.GrantCalls);
        Assert.Equal(0, await survivor.DispatchDueAsync("node-b"));
        Assert.Equal(FulfillmentOutcome.Review, (await survivor.DeliverAsync(manual.Id)).Outcome);

        var resent = await survivor.RetryManuallyAsync(exhausted.Id);

        Assert.True(resent.IsSettled);
        var settled = await fixture.LedgerAsync(manual);
        Assert.Equal(exhausted.Id, settled.Id);
        Assert.Equal(ledger.IdempotencyKey, settled.IdempotencyKey);
        Assert.Equal(FulfillmentStatusEnum.Success, settled.Status);
        Assert.Equal(5, settled.AttemptCount);
        Assert.Equal(before + 5, fixture.GameServer.GrantCalls);
        Assert.Equal(OrderStatusEnum.Shipped, (await fixture.ReloadAsync(manual)).Status);
        Assert.Equal(FulfillmentOutcome.Settled, (await survivor.RetryManuallyAsync(settled.Id)).Outcome);
        Assert.Equal(before + 5, fixture.GameServer.GrantCalls);
    }

    private static async Task<GameOrderEntity> CreatePaidAsync(PurchaseOrderFulfillmentFixture fixture, long amountMinor, string productId)
    {
        var order = await fixture.CreateOrderAsync(amountMinor, productId);
        await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, PurchaseOrderEnvironment.Sandbox, PurchaseOrderFulfillmentFixture.Fact(order, amountMinor));
        return await fixture.ReloadAsync(order);
    }

    private static FulfillmentDispatcher NewNode(PurchaseOrderFulfillmentFixture fixture)
    {
        return new FulfillmentDispatcher(fixture.Db.MainDb,
            new FulfillmentClient(new ClientApiTestHttpClientFactory(fixture.GameServer)), fixture.Options, fixture.Clock, fixture.Intents);
    }
}
