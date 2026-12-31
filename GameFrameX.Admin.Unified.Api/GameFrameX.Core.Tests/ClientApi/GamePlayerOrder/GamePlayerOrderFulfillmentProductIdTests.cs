using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.GamePlayerOrder;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;
using System.Text.Json;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 商品编号统一为 ProductId 后的线协议回归，全部走生产代码路径（真实建单 → 支付确认 → 账本占位 → 生产投递方法）：
/// 发货与退款报文的 ProductId 等于订单 ProductId 无损转换出的正 long，重试保持同一 ProductId 与幂等键，查回执请求不含商品字段；
/// 走数字协议但商品编号不是规范正整数时账本落为 invalid-product-id 且游戏服收不到任何请求；不走游戏服的订单仍接受非数字商品编号。
/// </summary>
public sealed class GamePlayerOrderFulfillmentProductIdTests
{
    private const long LegacyOrderId = 7501;
    private const string LegacyProductId = "30001";
    private const long LegacyPlayerId = 20001;

    [Theory]
    [InlineData("1", 1L)]
    [InlineData("100121", 100121L)]
    [InlineData("9223372036854775807", 9223372036854775807L)]
    public void TryToWireProductId_AcceptsCanonicalPositiveDecimalOnly(string productId, long expected)
    {
        Assert.True(FulfillmentProductId.TryToWireProductId(productId, out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("01")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1.0")]
    [InlineData("1e3")]
    [InlineData("gold")]
    [InlineData("9223372036854775808")]
    [InlineData("１２３")]
    public void TryToWireProductId_RejectsNonCanonicalValues_NeverYieldsZeroAsSuccess(string? productId)
    {
        Assert.False(FulfillmentProductId.TryToWireProductId(productId, out var value));
        Assert.Equal(0, value);
    }

    [Fact]
    public async Task DirectPurchase_GrantWireCarriesOrderProductIdAsPositiveLong_AndLedgerMirrorsOrder()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync(productId: "100121");
            // 支付事实携带渠道商品号：确认核心按订单 ProductId 等值核对，没有数值商品号回退。
            await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox,
                GamePlayerOrderFulfillmentFixture.Fact(order) with { ProductId = "100121" });
            var paid = await fixture.ReloadAsync(order);
            Assert.Equal("100121", paid.ProductId);

            var ledger = await fixture.LedgerAsync(paid);
            Assert.Equal(paid.ProductId, ledger.ProductId);
            Assert.Equal(FulfillmentKeys.Purchase(fixture.ApplicationId, paid.OrderId), ledger.IdempotencyKey);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, ledger.Status);

            var result = await fixture.Dispatcher.DeliverAsync(paid.Id);

            Assert.True(result.IsSettled);
            Assert.Equal(1, fixture.GameServer.GrantCalls);
            var body = SentBody(fixture, 0);
            Assert.Equal(JsonValueKind.Number, body.GetProperty("ProductId").ValueKind);
            Assert.Equal(100121L, WireProductId(body));
            Assert.True(WireProductId(body) > 0);
            Assert.Equal(ledger.IdempotencyKey, ReadString(body, "IdempotencyKey"));
            Assert.Equal(paid.OrderId, ReadString(body, "OrderId"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(paid)).Status);
            Assert.Equal(paid.ProductId, (await fixture.LedgerAsync(paid)).ProductId);
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await fixture.ReloadAsync(paid)).Status);
            // 结算后不再投递。
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(1, fixture.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task RedeliveryAfterPreSendFailure_KeepsSameProductIdAndIdempotencyKey()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync(amountMinor: 600, productId: "100001");
            var key = FulfillmentKeys.Purchase(fixture.ApplicationId, order.OrderId);
            fixture.GameServer.BeforeSendFailure = HttpRequestError.NameResolutionError;

            await fixture.Dispatcher.DeliverAsync(order.Id);

            var rejected = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, rejected.Status);
            Assert.Equal(FulfillmentReasons.NotSent, rejected.FailureReason);
            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            Assert.Equal(2, fixture.GameServer.GrantCalls);
            var first = SentBody(fixture, 0);
            var second = SentBody(fixture, 1);
            Assert.Equal(100001L, WireProductId(first));
            Assert.Equal(100001L, WireProductId(second));
            Assert.Equal(key, ReadString(first, "IdempotencyKey"));
            Assert.Equal(key, ReadString(second, "IdempotencyKey"));
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await fixture.LedgerAsync(order)).Status);
            Assert.Equal(1, fixture.GameServer.ReceiptCount);
        }
    }

    [Fact]
    public async Task LostAck_ReceiptQueryCarriesNoProductField_AndSettles()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreatePaidOrderAsync();
            fixture.GameServer.DropNextAckAfterPersist = true;
            await fixture.Dispatcher.DeliverAsync(order.Id);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await fixture.LedgerAsync(order)).Status);

            fixture.Clock.AdvanceSeconds(5);
            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            Assert.Equal(1, fixture.GameServer.GrantCalls);
            Assert.Equal(1, fixture.GameServer.QueryCalls);
            var query = SentBody(fixture, 1);
            Assert.False(HasProperty(query, "ProductId"));
            Assert.Equal(FulfillmentKeys.Purchase(fixture.ApplicationId, order.OrderId), ReadString(query, "IdempotencyKey"));
            Assert.Equal(order.OrderId, ReadString(query, "OrderId"));
            Assert.Equal(GamePlayerOrderTestContext.PlayerId, ReadInt64(query, "PlayerId"));
            Assert.Equal(64, ReadString(query, "GrantDigest").Length);
            var settled = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, settled.Status);
            Assert.False(string.IsNullOrEmpty(settled.ReceiptId));
            Assert.Equal(order.ProductId, settled.ProductId);
        }
    }

    [Fact]
    public async Task RefundOfDeliveredLegacyOrder_RevokeWireCarriesOrderProductId_AndSameSourceAsGrant()
    {
        var (db, ownership) = FulfillmentTestDatabase.Create();
        using (ownership)
        {
            db.Aop.DataExecuting = SqlSugarAopHelper.HandleBaseAudit;
            db.CodeFirst.InitTables<GameAreaEntity, GamePlayerEntity, GamePlayerOrderEntity, GamePlayerOrderFulfillmentEntity, GamePlayerOrderChannelTransactionEntity>();
            db.CodeFirst.InitTables<ApplicationEntity>();
            ReadServiceTestAuthorization.Insert(db, new ApplicationEntity { Id = ReadServiceTestAuthorization.ApplicationId, Name = "product-id", Code = "product-id", IsEnabled = true });
            var clock = new MutableTimeProvider(1_800_000_000);
            var gameServer = new FakeGameServerHandler(clock);
            var intents = new GamePlayerOrderFulfillmentIntentService(db, clock);
            var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db, new FulfillmentClient(new ClientApiTestHttpClientFactory(gameServer), FulfillmentTestOptions.Signed), new FulfillmentOptions(), clock, intents);
            var refunds = new GamePlayerOrderRefundService(db, intents, dispatcher, clock);
            await FulfillmentTestSeed.SeedAsync(db, LegacyOrderId);
            var order = await db.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == LegacyOrderId);
            Assert.Equal(LegacyProductId, order.ProductId);

            // 旧渠道已付订单：先发货，再渠道退款扣回；两条报文的 ProductId 同源取订单 ProductId。
            Assert.True((await dispatcher.DeliverAsync(LegacyOrderId)).IsSettled);
            var revoked = await refunds.RecordChannelRefundAsync(LegacyOrderId, "chargeback");

            Assert.True(revoked.IsSettled);
            Assert.Equal(1, gameServer.GrantCalls);
            Assert.Equal(1, gameServer.RevokeCalls);
            Assert.Equal(2, gameServer.SeenBodies.Count);
            var grant = JsonDocument.Parse(gameServer.SeenBodies[0]).RootElement.Clone();
            var revoke = JsonDocument.Parse(gameServer.SeenBodies[1]).RootElement.Clone();
            Assert.Equal(30001L, WireProductId(grant));
            Assert.Equal(30001L, WireProductId(revoke));
            Assert.Equal(FulfillmentKeys.Purchase(ReadServiceTestAuthorization.ApplicationId, order.OrderId), ReadString(grant, "IdempotencyKey"));
            Assert.Equal(FulfillmentKeys.Refund(ReadServiceTestAuthorization.ApplicationId, order.OrderId), ReadString(revoke, "IdempotencyKey"));
            // 退款报文用 PlayerId（发货用 PlayerId）。
            Assert.Equal(LegacyPlayerId, ReadInt64(revoke, "PlayerId"));
            var purchase = await intents.FindPurchaseAsync(ReadServiceTestAuthorization.ApplicationId, LegacyOrderId);
            var refund = await intents.FindRefundAsync(ReadServiceTestAuthorization.ApplicationId, LegacyOrderId);
            Assert.Equal(LegacyProductId, purchase!.ProductId);
            Assert.Equal(LegacyProductId, refund!.ProductId);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, refund.Status);
            Assert.Equal(GamePlayerOrderStatusEnum.Refunded, (await db.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == LegacyOrderId)).Status);
        }
    }

    [Theory]
    [InlineData("gold")]
    [InlineData("0123")]
    [InlineData("0")]
    [InlineData("99999999999999999999")]
    [InlineData("+5")]
    [InlineData(" 5")]
    public async Task NumericProtocol_WithNonCanonicalProductId_LandsInvalidProductIdWithoutSending(string productId)
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            // 模拟存量或被改写的订单：真实建单只接受目录内商品，这里直接改写订单行再走生产确认与投递。
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.ProductId == productId).Where(row => row.Id == order.Id).ExecuteCommandAsync();

            var confirmed = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));

            Assert.Equal(ChannelTransactionResult.Confirmed, confirmed.Result);
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, ledger.Status);
            Assert.Equal(FulfillmentReasons.InvalidProductId, ledger.FailureReason);
            Assert.Null(ledger.NextRetryAt);
            Assert.Equal(0, ledger.AttemptCount);
            Assert.Equal(productId, ledger.ProductId);
            var result = await fixture.Dispatcher.DeliverAsync(order.Id);
            Assert.Equal(FulfillmentOutcome.Review, result.Outcome);
            Assert.Equal(0, await fixture.Dispatcher.DispatchDueAsync("worker-a"));
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Equal(0, fixture.GameServer.QueryCalls);
            Assert.Equal(0, fixture.GameServer.RevokeCalls);
            Assert.Empty(fixture.GameServer.SeenBodies);

            // 人工补发复位后仍在前置门被拦：不发出任何请求，原因码不变，投递次数不增加。
            var retry = await fixture.Dispatcher.RetryManuallyAsync(ledger.Id);
            Assert.Equal(FulfillmentOutcome.Review, retry.Outcome);
            var after = await fixture.LedgerAsync(order);
            Assert.Equal(FulfillmentReasons.InvalidProductId, after.FailureReason);
            Assert.Equal(0, after.AttemptCount);
            Assert.Empty(fixture.GameServer.SeenBodies);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(order)).Status);
        }
    }

    [Fact]
    public async Task ServerlessOrder_AcceptsNonNumericProductId_AndFailsOnTargetInstead()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var order = await fixture.CreateOrderAsync();
            await fixture.Db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.ProductId == "gold.premium").Where(row => row.Id == order.Id).ExecuteCommandAsync();
            // 无服业务：区服不再配置游戏服 HTTP 根地址，订单不会走数字协议，string 商品编号不做数字校验。
            await fixture.Db.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == string.Empty).Where(row => row.Id == GamePlayerOrderTestContext.AreaId).ExecuteCommandAsync();

            var confirmed = await fixture.CreatePaymentService().ConfirmPaidAsync(fixture.ApplicationId, GamePlayerOrderEnvironment.Sandbox, GamePlayerOrderFulfillmentFixture.Fact(order));

            Assert.Equal(ChannelTransactionResult.Confirmed, confirmed.Result);
            var ledger = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, ledger.Status);
            Assert.Null(ledger.FailureReason);
            Assert.Equal("gold.premium", ledger.ProductId);

            Assert.Equal(1, await fixture.Dispatcher.DispatchDueAsync("worker-a"));

            var after = await fixture.LedgerAsync(order);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, after.Status);
            Assert.Equal(FulfillmentReasons.TargetInvalid, after.FailureReason);
            Assert.Equal(0, fixture.GameServer.GrantCalls);
            Assert.Empty(fixture.GameServer.SeenBodies);
        }
    }

    private static JsonElement SentBody(GamePlayerOrderFulfillmentFixture fixture, int index)
    {
        return JsonDocument.Parse(fixture.GameServer.SeenBodies[index]).RootElement.Clone();
    }

    private static bool HasProperty(JsonElement body, string name)
    {
        return body.EnumerateObject().Any(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static long WireProductId(JsonElement body)
    {
        return ReadInt64(body, "ProductId");
    }

    private static long ReadInt64(JsonElement body, string name)
    {
        return body.EnumerateObject().Single(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value.GetInt64();
    }

    private static string ReadString(JsonElement body, string name)
    {
        return body.EnumerateObject().Single(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value.GetString()!;
    }
}
