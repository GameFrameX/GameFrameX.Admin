using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 发货夹具：可控时钟、投递配置与假游戏服，并提供建单、确认支付、读取账本行与投递的快捷入口。
/// 订单与账本行都在同一个测试库里，回调内联投递与后台领取共用同一个投递器。
/// </summary>
internal sealed class PurchaseOrderFulfillmentFixture : IDisposable
{
    private PurchaseOrderFulfillmentFixture()
    {
    }

    public ClientApiTestDb Db { get; } = ClientApiTestDb.CreatePostgres();

    public MutableTimeProvider Clock { get; } = new(1_800_000_000);

    public FakeGameServerHandler GameServer { get; private set; } = null!;

    public FulfillmentOptions Options { get; private set; } = null!;

    public FulfillmentIntentService Intents { get; private set; } = null!;

    public FulfillmentDispatcher Dispatcher { get; private set; } = null!;

    public FulfillmentRefundService Refunds { get; private set; } = null!;

    public FulfillmentReconciliationService Reconciliation { get; private set; } = null!;

    public long ApplicationId => Db.TestApplication.Id;

    public static async Task<PurchaseOrderFulfillmentFixture> CreateAsync()
    {
        var options = new FulfillmentOptions { RetrySeconds = new[] { 5, 30, 120 }, ReviewAfterSeconds = 86400, LeaseSeconds = 60 };
        var fixture = new PurchaseOrderFulfillmentFixture { Options = options };
        // 游戏服与全部服务共用同一个可控时钟，推进 fixture.Clock 即同时推进退避判定与回执时间。
        fixture.GameServer = new FakeGameServerHandler(fixture.Clock);
        fixture.Intents = new FulfillmentIntentService(fixture.Db.MainDb, fixture.Clock);
        fixture.Dispatcher = new FulfillmentDispatcher(fixture.Db.MainDb,
            new FulfillmentClient(new ClientApiTestHttpClientFactory(fixture.GameServer), FulfillmentTestOptions.Signed), options, fixture.Clock, fixture.Intents);
        fixture.Refunds = new FulfillmentRefundService(fixture.Db.MainDb, fixture.Intents, fixture.Dispatcher, fixture.Clock);
        fixture.Reconciliation = new FulfillmentReconciliationService(fixture.Db.MainDb, fixture.Intents, fixture.Clock);
        await PurchaseOrderTestContext.SeedAsync(fixture.Db);
        return fixture;
    }

    public PurchaseOrderPaymentService CreatePaymentService()
    {
        return new PurchaseOrderPaymentService(Db.MainDb, Clock);
    }

    public async Task<GameOrderEntity> CreateOrderAsync(long amountMinor = 12800, string productId = "100121")
    {
        var controller = PurchaseOrderTestContext.CreateController(Db, clock: Clock);
        var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
            PurchaseOrderTestContext.Create(Db.TestApplication.Id, productId: productId))));
        var publicId = data.GetProperty("OrderId").GetString();
        return await Db.MainDb.Queryable<GameOrderEntity>().SingleAsync(row => row.OrderId == publicId);
    }

    public async Task<GameOrderEntity> CreatePaidOrderAsync(long amountMinor = 12800, string productId = "100121")
    {
        var order = await CreateOrderAsync(amountMinor, productId);
        await CreatePaymentService().ConfirmPaidAsync(ApplicationId, PurchaseOrderEnvironment.Sandbox, Fact(order, amountMinor));
        return await ReloadAsync(order);
    }

    public Task<GameOrderEntity> ReloadAsync(GameOrderEntity order)
    {
        return Db.MainDb.Queryable<GameOrderEntity>().SingleAsync(row => row.Id == order.Id);
    }

    /// <summary>订单的采购发放账本行。</summary>
    public Task<GameOrderFulfillmentEntity> LedgerAsync(GameOrderEntity order)
    {
        return Db.MainDb.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Purchase);
    }

    public Task<GameRoleEntity> RoleAsync(long roleId)
    {
        return Db.MainDb.Queryable<GameRoleEntity>().SingleAsync(row => row.Id == roleId);
    }

    public static PurchaseOrderPaymentFact Fact(GameOrderEntity order, long? amountMinor = null, string? transactionId = null)
    {
        return new PurchaseOrderPaymentFact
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
