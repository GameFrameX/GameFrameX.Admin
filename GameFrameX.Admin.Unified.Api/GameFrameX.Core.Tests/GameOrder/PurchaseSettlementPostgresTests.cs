using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameOrder;

/// <summary>
/// PostgreSQL 上结算并发与退款收敛：两个投递器实例争用同一账本行，发放与累充只落定一次；已发放的旧渠道订单退款按键扣回一次。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class PurchaseSettlementPostgresTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public PurchaseSettlementPostgresTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    [SkippableFact]
    public async Task TwoDispatchers_RacingOnExpiredLease_SettleOnce()
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            fixture.GameServer.AfterGrant = async () =>
            {
                // 内联投递在游戏服落回执后、本地结算前卡住，租约到期；后台实例接管后只能按键核对并结算。
                fixture.Clock.AdvanceSeconds(61);
                Assert.Equal(1, await fixture.Recovery.DispatchDueAsync("recovery"));
            };

            var inline = await fixture.Inline.DeliverAsync(fixture.OrderId);
            fixture.GameServer.AfterGrant = null;

            Assert.Equal(FulfillmentOutcome.Settled, inline.Outcome);
            await fixture.FactsAsync(FulfillmentStatusEnum.Success, OrderStatusEnum.Shipped, 100, grants: 1, queries: 1);
            Assert.Equal(0, await fixture.Recovery.DispatchDueAsync("recovery"));
            await fixture.FactsAsync(FulfillmentStatusEnum.Success, OrderStatusEnum.Shipped, 100, grants: 1, queries: 1);
        }
    }

    [SkippableFact]
    public async Task InlineDispatcher_SettlesWhileSecondDispatcherFindsNothingDue()
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.GameServer.AfterGrant = () =>
            {
                entered.TrySetResult();
                return release.Task.WaitAsync(TimeSpan.FromSeconds(20));
            };
            var inline = fixture.Inline.DeliverAsync(fixture.OrderId);
            try
            {
                // 必须先确认内联持有租约，否则接管者可能先取得租约并等待本测试自身放行。
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(0, await fixture.Recovery.DispatchDueAsync("recovery"));
                Assert.Equal(FulfillmentOutcome.Busy, (await fixture.Recovery.DeliverAsync(fixture.OrderId)).Outcome);
            }
            finally
            {
                release.TrySetResult();
            }
            Assert.True((await inline).IsSettled);

            await fixture.FactsAsync(FulfillmentStatusEnum.Success, OrderStatusEnum.Shipped, 100, grants: 1, queries: 0);
        }
    }

    [SkippableFact]
    public async Task ConfirmedPurchase_RefundRevokesOnceAndClawsBack()
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            Assert.True((await fixture.Inline.DeliverAsync(fixture.OrderId)).IsSettled);
            await fixture.FactsAsync(FulfillmentStatusEnum.Success, OrderStatusEnum.Shipped, 100, grants: 1, queries: 0);

            var refund = await fixture.Refunds.RecordChannelRefundAsync(fixture.OrderId, "settlement");
            var replay = await fixture.Refunds.RecordChannelRefundAsync(fixture.OrderId, "settlement");

            Assert.True(refund.IsSettled);
            Assert.True(replay.IsSettled);
            Assert.Equal(OrderStatusEnum.Refunded, (await fixture.Db.Queryable<GameOrderEntity>().SingleAsync()).Status);
            Assert.Equal(0, (await fixture.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            var rows = await fixture.Db.Queryable<GameOrderFulfillmentEntity>().OrderBy(row => row.Id).ToListAsync();
            Assert.Equal(new[] { FulfillmentTypeEnum.Purchase, FulfillmentTypeEnum.Refund }, rows.Select(row => row.Type));
            Assert.Equal(new[] { FulfillmentStatusEnum.Success, FulfillmentStatusEnum.Success }, rows.Select(row => row.Status));
            Assert.Equal(FulfillmentKeys.Refund(fixture.ApplicationId, fixture.PublicOrderId), rows[1].IdempotencyKey);
            Assert.NotNull(rows[1].ReceiptId);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.RevokeCalls);
            Assert.Equal(2, fixture.GameServer.ReceiptCount);
        }
    }

    [SkippableFact]
    public async Task UndeliveredPurchase_RefundVoidsWithoutTouchingGameServer()
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            var purchase = await fixture.Intents.EnsurePurchaseIntentAsync(await fixture.OrderAsync());

            var refund = await fixture.Refunds.RecordChannelRefundAsync(fixture.OrderId, "settlement");

            Assert.Equal(FulfillmentOutcome.Voided, refund.Outcome);
            Assert.Equal(OrderStatusEnum.Voided, (await fixture.OrderAsync()).Status);
            Assert.Equal(FulfillmentStatusEnum.Voided, (await fixture.Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Id == purchase.Id)).Status);
            Assert.Equal(FulfillmentStatusEnum.Voided, (await fixture.Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Type == FulfillmentTypeEnum.Refund)).Status);
            Assert.Equal(0, (await fixture.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
            Assert.Equal(0, await fixture.Recovery.DispatchDueAsync("recovery"));
        }
    }

    private sealed class SettlementFixture : IAsyncDisposable
    {
        private readonly PostgresTestDatabase _pg;

        private SettlementFixture(PostgresTestDatabase pg)
        {
            _pg = pg;
            var config = pg.BuildDbConfig("main", false);
            GameFrameX.Core.SqlSugar.SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            // 账本行主键依赖审计 AOP 分配雪花 Id，缺少时所有账本行主键同为 0 而互相冲突。
            config.AopEvents = new global::SqlSugar.AopEvents { DataExecuting = GameFrameX.Core.SqlSugar.SqlSugarAopHelper.HandleBaseAudit };
            Db = new SqlSugarScope(config);
            Db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameOrderEntity, GameOrderFulfillmentEntity, GameOrderChannelTransactionEntity>();
            GameServer = new FakeGameServerHandler(Clock);
            Intents = new FulfillmentIntentService(Db, Clock);
            var options = new FulfillmentOptions();
            Inline = new FulfillmentDispatcher(Db, new FulfillmentClient(new ClientApiTestHttpClientFactory(GameServer), FulfillmentTestOptions.Signed), options, Clock, Intents);
            Recovery = new FulfillmentDispatcher(Db, new FulfillmentClient(new ClientApiTestHttpClientFactory(GameServer), FulfillmentTestOptions.Signed), options, Clock, Intents);
            Refunds = new FulfillmentRefundService(Db, Intents, Inline, Clock);
        }

        internal SqlSugarScope Db { get; }

        internal MutableTimeProvider Clock { get; } = new(1_800_000_000);

        internal FakeGameServerHandler GameServer { get; }

        internal FulfillmentIntentService Intents { get; }

        internal FulfillmentDispatcher Inline { get; }

        internal FulfillmentDispatcher Recovery { get; }

        internal FulfillmentRefundService Refunds { get; }

        internal long OrderId => 7001;

        internal long ApplicationId => ReadServiceTestAuthorization.ApplicationId;

        internal string PublicOrderId => $"provider-{OrderId}";

        internal static async Task<SettlementFixture> StartAsync()
        {
            Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
            var fixture = new SettlementFixture(pg!);
            await FulfillmentTestSeed.SeedAsync(fixture.Db, fixture.OrderId);
            return fixture;
        }

        internal Task<GameOrderEntity> OrderAsync() => Db.Queryable<GameOrderEntity>().SingleAsync(row => row.Id == OrderId);

        internal async Task FactsAsync(FulfillmentStatusEnum status, OrderStatusEnum orderStatus, int recharge, int grants, int queries)
        {
            var ledger = await Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Type == FulfillmentTypeEnum.Purchase);
            var order = await OrderAsync();
            var role = await Db.Queryable<GameRoleEntity>().SingleAsync();
            Assert.Equal(status, ledger.Status);
            Assert.Null(ledger.FailureReason);
            Assert.Equal(orderStatus, order.Status);
            Assert.Equal(recharge, role.AllRecharge);
            Assert.Equal(grants, GameServer.GrantCalls);
            Assert.Equal(queries, GameServer.QueryCalls);
            Assert.Equal(1, GameServer.ReceiptCount);
        }

        public async ValueTask DisposeAsync()
        {
            Db.Dispose();
            _pg.Dispose();
            await ValueTask.CompletedTask;
        }
    }
}
