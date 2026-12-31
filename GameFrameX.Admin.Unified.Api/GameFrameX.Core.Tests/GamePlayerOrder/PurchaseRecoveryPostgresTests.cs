using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

/// <summary>
/// PostgreSQL 上投递结果未知与结算写入故障下的收敛：发放绝不重复，订单、账本与累充要么一起落定，要么一起保持未落定。
/// </summary>
public sealed class PurchaseRecoveryPostgresTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public PurchaseRecoveryPostgresTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    [SkippableTheory]
    [InlineData("success")]
    [InlineData("reject")]
    [InlineData("ack-lost")]
    [InlineData("before-order")]
    [InlineData("before-recharge")]
    [InlineData("before-ledger-success")]
    public async Task Purchase_SettlesExactlyOnceAcrossFaults(string fault)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            GameFrameX.Core.SqlSugar.SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            // 账本行主键依赖审计 AOP 分配雪花 Id，缺少时所有账本行主键同为 0 而互相冲突。
            config.AopEvents = new global::SqlSugar.AopEvents { DataExecuting = GameFrameX.Core.SqlSugar.SqlSugarAopHelper.HandleBaseAudit };
            using (var db = new SqlSugarScope(config))
            {
                db.CodeFirst.InitTables<GameAreaEntity, GamePlayerEntity, GamePlayerOrderEntity, GamePlayerOrderFulfillmentEntity, GamePlayerOrderChannelTransactionEntity>();
                var clock = new MutableTimeProvider(1_800_000_000);
                var gameServer = new FakeGameServerHandler(clock);
                var intents = new GamePlayerOrderFulfillmentIntentService(db, clock);
                var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db, new FulfillmentClient(new ClientApiTestHttpClientFactory(gameServer), FulfillmentTestOptions.Signed), new FulfillmentOptions(), clock, intents);
                const long orderId = 7001;
                await FulfillmentTestSeed.SeedAsync(db, orderId);
                var expectedGrants = 1;
                var expectedQueries = 0;

                var table = fault switch
                {
                    "before-order" => "game_player_order_entity",
                    "before-recharge" => "game_player_entity",
                    "before-ledger-success" => "game_player_order_fulfillment_entity",
                    _ => null,
                };
                if (table != null)
                {
                    var predicate = fault == "before-ledger-success" ? " WHEN (NEW.status = 2)" : string.Empty;
                    db.Ado.ExecuteCommand("CREATE FUNCTION reject_write() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$");
                    db.Ado.ExecuteCommand($"CREATE TRIGGER reject_write BEFORE UPDATE ON {table} FOR EACH ROW{predicate} EXECUTE FUNCTION reject_write()");
                    expectedQueries = 1;
                }

                async Task Facts(GamePlayerOrderFulfillmentStatusEnum status, bool shipped, int grants, int queries)
                {
                    var ledger = await db.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync();
                    var order = await db.Queryable<GamePlayerOrderEntity>().SingleAsync();
                    var player = await db.Queryable<GamePlayerEntity>().SingleAsync();
                    var transaction = await db.Queryable<GamePlayerOrderChannelTransactionEntity>().SingleAsync();
                    _output.WriteLine($"{fault}: ledger={ledger.Status} attempts={ledger.AttemptCount} order={order.Status} recharge={player.AllRecharge} grants={gameServer.GrantCalls} queries={gameServer.QueryCalls}");
                    Assert.Equal(status, ledger.Status);
                    Assert.Equal(shipped, ledger.ReceiptId != null);
                    Assert.Equal(shipped ? GamePlayerOrderStatusEnum.Shipped : GamePlayerOrderStatusEnum.NotShipped, order.Status);
                    Assert.Equal(shipped ? 100 : 0, player.AllRecharge);
                    Assert.Equal(grants, gameServer.GrantCalls);
                    Assert.Equal(1, gameServer.ReceiptCount);
                    Assert.Equal(queries, gameServer.QueryCalls);
                    Assert.Equal(0, gameServer.RevokeCalls);
                    Assert.Equal(FulfillmentKeys.Purchase(order.ApplicationId, order.OrderId), ledger.IdempotencyKey);
                    Assert.Equal(ledger.IdempotencyKey, Assert.Single(gameServer.SeenKeys.Distinct()));
                    Assert.Equal(ChannelTransactionResult.Confirmed, transaction.Result);
                    Assert.Equal(orderId, transaction.OrderId);
                }

                if (table != null)
                {
                    await Assert.ThrowsAnyAsync<Exception>(() => dispatcher.DeliverAsync(orderId));
                    await Facts(GamePlayerOrderFulfillmentStatusEnum.InFlight, false, 1, 0);
                    Assert.Equal(FulfillmentOutcome.Busy, (await dispatcher.DeliverAsync(orderId)).Outcome);
                    Assert.Equal(0, await dispatcher.DispatchDueAsync("recovery"));
                    await Facts(GamePlayerOrderFulfillmentStatusEnum.InFlight, false, 1, 0);
                    db.Ado.ExecuteCommand($"DROP TRIGGER reject_write ON {table}");
                    clock.AdvanceSeconds(61);
                }
                else if (fault == "reject")
                {
                    gameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;
                    Assert.Equal(FulfillmentOutcome.Rejected, (await dispatcher.DeliverAsync(orderId)).Outcome);
                    var pending = await db.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync();
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, pending.Status);
                    Assert.Equal(clock.UnixSeconds + 5, pending.NextRetryAt);
                    Assert.Equal(1, pending.AttemptCount);
                    Assert.Equal(0, await dispatcher.DispatchDueAsync("recovery"));
                    Assert.Equal(1, gameServer.GrantCalls);
                    Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await db.Queryable<GamePlayerOrderEntity>().SingleAsync()).Status);
                    clock.AdvanceSeconds(5);
                    expectedGrants = 2;
                }
                else if (fault == "ack-lost")
                {
                    gameServer.DropNextAckAfterPersist = true;
                    Assert.Equal(FulfillmentOutcome.Retry, (await dispatcher.DeliverAsync(orderId)).Outcome);
                    var awaiting = await db.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync();
                    Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, awaiting.Status);
                    Assert.Equal("receipt-unconfirmed", awaiting.FailureReason);
                    Assert.Equal(0, await dispatcher.DispatchDueAsync("recovery"));
                    Assert.Equal(1, gameServer.GrantCalls);
                    clock.AdvanceSeconds(5);
                    expectedQueries = 1;
                }
                else if (fault == "success")
                {
                    // 无故障：待投递意图由后台循环一次投递并结算。
                    await intents.EnsurePurchaseIntentAsync(await db.Queryable<GamePlayerOrderEntity>().SingleAsync());
                }
                Assert.Equal(1, await dispatcher.DispatchDueAsync("recovery"));
                await Facts(GamePlayerOrderFulfillmentStatusEnum.Success, true, expectedGrants, expectedQueries);
                Assert.Equal(0, await dispatcher.DispatchDueAsync("recovery"));
                Assert.True((await dispatcher.DeliverAsync(orderId)).IsSettled);
                await Facts(GamePlayerOrderFulfillmentStatusEnum.Success, true, expectedGrants, expectedQueries);
            }
        }
    }
}
