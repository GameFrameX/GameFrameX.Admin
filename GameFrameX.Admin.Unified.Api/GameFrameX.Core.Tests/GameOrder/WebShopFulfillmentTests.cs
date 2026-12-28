using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.GameOrder;

/// <summary>
/// 网页商城订单在统一发货账本上的履约：回调 → 账本占位 → 投递器。以假游戏服 + SQLite + 可控时钟观察
/// 账本行状态、订单状态、角色累充与游戏服调用次数；场景与内购一侧（<see cref="FulfillmentDispatcherTests"/>）各覆盖一遍。
/// </summary>
public sealed class WebShopFulfillmentTests
{
    /// <summary>明确拒绝重投序列中的一次：注入的业务码与期望的退避秒数（0 表示转人工）。</summary>
    private sealed record Rejection(int Code, int Backoff);

    /// <summary>
    /// b. 重复回调与并发回调：同一屏障放行两次，不重复发货、不重复累充、只有一条账本行。
    /// 第一个回调进入游戏服发放（租约持有中）后由屏障放行第二个回调；第二个只能等待持有者结果，随后按已入账回放。
    /// </summary>
    [Fact]
    public async Task ConcurrentCallbacks_SettleOnce_WithSingleLedgerRowAndRecharge()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            var firstInGrant = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.GameServer.AfterGrant = async () => { firstInGrant.TrySetResult(); await Task.Delay(300); };
            var controllers = Fixture.Controllers(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Dispatcher, 2);
            var request = WebShopTestContext.SignedNotify(orderId);

            var winner = controllers[0].NotifyWebShop(request);
            await firstInGrant.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var loser = controllers[1].NotifyWebShop(request);
            var results = new[] { ClientApiResultReader.Read(await winner), ClientApiResultReader.Read(await loser) };

            Assert.All(results, root => Assert.Equal(0, ClientApiResultReader.Code(root)));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.QueryCalls);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.RoleAsync()).AllRecharge);
            var ledger = Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(FulfillmentStatusEnum.Success, ledger.Status);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.Db.TestApplication.Id, orderId), ledger.IdempotencyKey);
            Assert.Equal(new[] { ledger.IdempotencyKey }, fixture.GameServer.SeenKeys.Distinct().ToArray());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// d. 明确拒绝：退避重投三次（5 / 30 / 120 秒）后转人工，AttemptCount 与 NextRetryAt 符合 FulfillmentOptions；
    /// 回调本身应答成功；人工补发复位原意图恰再投一次。
    /// </summary>
    [Fact]
    public async Task ExplicitRejection_BacksOffThreeTimes_ThenReviews_AndManualResendSettlesOnce()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.NextBusinessCode = 1001;
            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            var pending = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.Pending, pending.Status);
            Assert.StartsWith("rejected: ", pending.FailureReason);
            Assert.Equal(1, pending.AttemptCount);
            Assert.Equal(fixture.Clock.UnixSeconds + 5, pending.NextRetryAt);
            Assert.Equal(FulfillmentOutcome.NotDue, (await fixture.Dispatcher.DeliverAsync(await fixture.OrderIdOf(orderId))).Outcome);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));

            foreach (var rejection in new[] { new Rejection(1002, 30), new Rejection(1003, 120), new Rejection(1004, 0) })
            {
                fixture.Clock.AdvanceSeconds(fixture.Options.BackoffFor((await fixture.LedgerAsync()).AttemptCount));
                fixture.GameServer.NextBusinessCode = rejection.Code;
                Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
                if (rejection.Backoff > 0)
                {
                    var row = await fixture.LedgerAsync();
                    Assert.Equal(FulfillmentStatusEnum.Pending, row.Status);
                    Assert.Equal(fixture.Clock.UnixSeconds + rejection.Backoff, row.NextRetryAt);
                }
            }

            var exhausted = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.Review, exhausted.Status);
            Assert.StartsWith("rejected: ", exhausted.FailureReason);
            Assert.Equal(4, exhausted.AttemptCount);
            Assert.Null(exhausted.NextRetryAt);
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.RoleAsync()).AllRecharge);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);

            // e. 人工补发：投递次数不清零，只换取一次投递；再次入账后对已成功行幂等。
            Assert.True((await fixture.Dispatcher.RetryManuallyAsync(exhausted.Id)).IsSettled);
            Assert.Equal(FulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(5, (await fixture.LedgerAsync()).AttemptCount);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.RoleAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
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
    /// d. 应答丢失只核对不重投：游戏服已持久发放但回执丢失，后台按键核对后结算，游戏服恰一发放。
    /// </summary>
    [Fact]
    public async Task LostAck_QuriesReceiptAndSettles_WithoutRedelivery()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.DropNextAckAfterPersist = true;

            var callback = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(callback));
            var awaiting = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
            Assert.Equal("receipt-unconfirmed", awaiting.FailureReason);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);

            // 离线/未知期间的重复通知：回调成功，不新增账本行，也不重投
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)))));
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));

            Assert.Equal(FulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.RoleAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Single(await fixture.LedgersAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>
    /// 区服离线：回调成功、账本 AwaitingReceipt 零发放；离线期间的重复通知不产生第二条账本行；
    /// 恢复后超过 ReviewAfterSeconds 转 overdue 待人工，人工补发恰好发放一次。
    /// </summary>
    [Fact]
    public async Task AreaOffline_CallbackSucceedsWithoutDelivery_RepeatNotifyKeepsSingleRow_ManualResendGrantsOnce()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.FailNext();
            var first = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(first));
            var awaiting = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            Assert.Empty(fixture.GameServer.SeenItems);
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.RoleAsync()).AllRecharge);

            var second = ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)));
            Assert.Equal(0, ClientApiResultReader.Code(second));
            Assert.Single(await fixture.LedgersAsync());
            Assert.Equal(0, fixture.GameServer.QueryCalls);

            // 区服恢复但请求从未到达游戏服：核对查无记录，只核对不重投，直至超时转人工
            fixture.Clock.AdvanceSeconds(fixture.Options.ReviewAfterSeconds + 1);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
            var overdue = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.Review, overdue.Status);
            Assert.Equal("overdue", overdue.FailureReason);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);

            Assert.True((await fixture.Dispatcher.RetryManuallyAsync(overdue.Id)).IsSettled);
            Assert.Equal(FulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.RoleAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
            Assert.Single(await fixture.LedgersAsync());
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
    [InlineData("role-deleted")]
    [InlineData("role-moved")]
    public async Task TargetInvalidAfterConfirmation_ReviewsWithoutDelivery(string mismatch)
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            fixture.GameServer.NextBusinessCode = 1001;
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await fixture.Controller.NotifyWebShop(WebShopTestContext.SignedNotify(orderId)))));
            if (mismatch == "role-deleted")
            {
                await fixture.Db.MainDb.Updateable<GameRoleEntity>().SetColumns(role => role.IsDeleted == true).Where(role => role.Id == 3001).ExecuteCommandAsync();
            }
            else
            {
                await fixture.Db.MainDb.Updateable<GameRoleEntity>().SetColumns(role => role.AreaId == 9999).Where(role => role.Id == 3001).ExecuteCommandAsync();
            }

            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));

            var ledger = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal("target-invalid", ledger.FailureReason);
            Assert.Equal(1, ledger.AttemptCount);
            Assert.Equal(0, fixture.GameServer.ReceiptCount);
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, (await fixture.RoleAsync()).AllRecharge);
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
            Assert.Equal(OrderStatusEnum.Unpaid, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            // 对账补建只看已付订单：未付款订单不会被补建意图
            Assert.Equal(0, await new FulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>e. 后台补发：认领后内联投递未发生的意图由 DispatchDueAsync 领取并成功（与 FulfillmentWorker 同一入口）。</summary>
    [Fact]
    public async Task WorkerClaimsDueIntent_AndReconciliationRebuildsMissingIntent_WithZeroSecondGrant()
    {
        var fixture = await Fixture.CreateAsync();
        try
        {
            var orderId = (await WebShopTestContext.SeedUnpaidOrderAsync(fixture.Db)).OrderId;
            // 模拟认领方在意图占位前中断：订单已付款未发货、没有任何账本行，由对账补建
            await fixture.Db.MainDb.Updateable<GameOrderEntity>().SetColumns(order => new GameOrderEntity { Status = OrderStatusEnum.NotShipped, ProviderTransactionId = "provider-" + orderId })
                .Where(order => order.OrderId == orderId).ExecuteCommandAsync();

            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(1, await new FulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
            var ledger = await fixture.LedgerAsync();
            Assert.Equal(FulfillmentStatusEnum.Pending, ledger.Status);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.Db.TestApplication.Id, orderId), ledger.IdempotencyKey);

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker"));
            Assert.Equal(FulfillmentStatusEnum.Success, (await fixture.LedgerAsync()).Status);
            Assert.Equal(OrderStatusEnum.Shipped, (await fixture.OrderAsync(orderId)).Status);
            Assert.Equal(650, (await fixture.RoleAsync()).AllRecharge);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(0, await new FulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock).RepairMissingIntentsAsync());
            Assert.Single(await fixture.LedgersAsync());
        }
        finally
        {
            fixture.Dispose();
        }
    }

    /// <summary>网页商城履约夹具：可控时钟、投递配置、假游戏服与账本表；回调内联投递与后台领取共用同一投递器。</summary>
    private sealed class Fixture : IDisposable
    {
        private Fixture()
        {
        }

        public ClientApiTestDb Db { get; } = new();

        public MutableTimeProvider Clock { get; } = new(1_800_000_000);

        public FulfillmentOptions Options { get; private set; } = null!;

        public FakeGameServerHandler GameServer { get; private set; } = null!;

        public FulfillmentIntentService Intents { get; private set; } = null!;

        public FulfillmentDispatcher Dispatcher { get; private set; } = null!;

        public GameWebShopController Controller { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture { Options = new FulfillmentOptions { RetrySeconds = new[] { 5, 30, 120 }, ReviewAfterSeconds = 600, LeaseSeconds = 60 } };
            fixture.Db.SeedShop();
            fixture.GameServer = new FakeGameServerHandler(fixture.Clock);
            fixture.Intents = new FulfillmentIntentService(fixture.Db.MainDb, fixture.Clock);
            fixture.Dispatcher = WebShopTestContext.CreateDispatcher(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Options);
            fixture.Controller = Controllers(fixture.Db, fixture.GameServer, fixture.Clock, fixture.Intents, fixture.Dispatcher, 1)[0];
            await Task.CompletedTask;
            return fixture;
        }

        /// <summary>同一账本、投递器与游戏服上的多个控制器实例，用于并发回调。</summary>
        public static GameWebShopController[] Controllers(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, FulfillmentIntentService intents, FulfillmentDispatcher dispatcher, int count)
        {
            return Enumerable.Range(0, count).Select(_ => WebShopTestContext.CreateController(db, handler, clock, intents, dispatcher)).ToArray();
        }

        public async Task<long> OrderIdOf(string publicOrderId) => (await Db.MainDb.Queryable<GameOrderEntity>().FirstAsync(order => order.OrderId == publicOrderId)).Id;


        public Task<GameOrderEntity> OrderAsync(string publicOrderId) => Db.MainDb.Queryable<GameOrderEntity>().FirstAsync(order => order.OrderId == publicOrderId);

        /// <summary>角色行绕过软删过滤器读取：角色被软删除后仍要确认累充未变。</summary>
        public Task<GameRoleEntity> RoleAsync() => Db.MainDb.Queryable<GameRoleEntity>().ClearFilter().SingleAsync(role => role.Id == 3001);

        public Task<GameOrderFulfillmentEntity> LedgerAsync() => Db.MainDb.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Type == FulfillmentTypeEnum.Purchase);

        public Task<List<GameOrderFulfillmentEntity>> LedgersAsync() => Db.MainDb.Queryable<GameOrderFulfillmentEntity>().ToListAsync();

        public void Dispose()
        {
            Db.Dispose();
        }
    }
}
