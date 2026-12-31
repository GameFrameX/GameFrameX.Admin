using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 发货夹具：可控时钟、投递配置与假游戏服，并提供建单、确认支付、读取账本行与投递的快捷入口。
/// 订单与账本行都在同一个测试库里，回调内联投递与后台领取共用同一个投递器。
/// </summary>
internal sealed class GamePlayerOrderFulfillmentFixture : IDisposable
{
    private GamePlayerOrderFulfillmentFixture()
    {
    }

    public ClientApiTestDb Db { get; } = ClientApiTestDb.CreatePostgres();

    public MutableTimeProvider Clock { get; } = new(1_800_000_000);

    public FakeGameServerHandler GameServer { get; private set; } = null!;

    public FulfillmentOptions Options { get; private set; } = null!;

    public GamePlayerOrderFulfillmentIntentService Intents { get; private set; } = null!;

    public GamePlayerOrderFulfillmentDispatcher Dispatcher { get; private set; } = null!;

    public GamePlayerOrderRefundService Refunds { get; private set; } = null!;

    public GamePlayerOrderFulfillmentReconciliationService Reconciliation { get; private set; } = null!;

    public long ApplicationId => Db.TestApplication.Id;

    public static async Task<GamePlayerOrderFulfillmentFixture> CreateAsync()
    {
        var options = new FulfillmentOptions { RetrySeconds = new[] { 5, 30, 120 }, ReviewAfterSeconds = 86400, LeaseSeconds = 60 };
        var fixture = new GamePlayerOrderFulfillmentFixture { Options = options };
        // 游戏服与全部服务共用同一个可控时钟，推进 fixture.Clock 即同时推进退避判定与回执时间。
        fixture.GameServer = new FakeGameServerHandler(fixture.Clock);
        fixture.Intents = new GamePlayerOrderFulfillmentIntentService(fixture.Db.MainDb, fixture.Clock);
        fixture.Dispatcher = new GamePlayerOrderFulfillmentDispatcher(fixture.Db.MainDb,
            new FulfillmentClient(new ClientApiTestHttpClientFactory(fixture.GameServer), FulfillmentTestOptions.Signed), options, fixture.Clock, fixture.Intents);
        fixture.Refunds = new GamePlayerOrderRefundService(fixture.Db.MainDb, fixture.Intents, fixture.Dispatcher, fixture.Clock);
        fixture.Reconciliation = new GamePlayerOrderFulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock);
        await GamePlayerOrderTestContext.SeedAsync(fixture.Db);
        return fixture;
    }

    public GamePlayerOrderPaymentService CreatePaymentService()
    {
        return new GamePlayerOrderPaymentService(Db.MainDb, Clock);
    }

    public async Task<GamePlayerOrderEntity> CreateOrderAsync(long amountMinor = 12800, string productId = "100121")
    {
        var controller = GamePlayerOrderTestContext.CreateController(Db, clock: Clock);
        var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
            GamePlayerOrderTestContext.Create(Db.TestApplication.Id, productId: productId))));
        var publicId = data.GetProperty("OrderId").GetString();
        return await Db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.OrderId == publicId);
    }

    public async Task<GamePlayerOrderEntity> CreatePaidOrderAsync(long amountMinor = 12800, string productId = "100121")
    {
        var order = await CreateOrderAsync(amountMinor, productId);
        await CreatePaymentService().ConfirmPaidAsync(ApplicationId, GamePlayerOrderEnvironment.Sandbox, Fact(order, amountMinor));
        return await ReloadAsync(order);
    }

    public Task<GamePlayerOrderEntity> ReloadAsync(GamePlayerOrderEntity order)
    {
        return Db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
    }

    /// <summary>订单的采购发放账本行。</summary>
    public Task<GamePlayerOrderFulfillmentEntity> LedgerAsync(GamePlayerOrderEntity order)
    {
        return Db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().SingleAsync(row => row.OrderId == order.Id && row.Type == GamePlayerOrderFulfillmentTypeEnum.Purchase);
    }

    public Task<GamePlayerEntity> PlayerAsync(long playerId)
    {
        return Db.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == playerId);
    }

    public static GamePlayerOrderPaymentFact Fact(GamePlayerOrderEntity order, long? amountMinor = null, string? transactionId = null)
    {
        return new GamePlayerOrderPaymentFact
        {
            Channel = order.PayChannel,
            MerchantScope = order.MerchantScope,
            OutTradeNo = order.OrderId,
            ProviderTransactionId = transactionId ?? "txn-" + order.OrderId,
            AmountMinor = amountMinor ?? order.Amount,
            Currency = order.Currency,
            PaidAt = 1_800_000_100,
        };
    }

    public void Dispose()
    {
        Db.Dispose();
    }
}
