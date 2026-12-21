using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 夹具：为履约测试准备签名密钥对、协议配置与假游戏服，并提供建单、确认支付与投递的快捷入口。
/// </summary>
internal sealed class PurchaseOrderFulfillmentFixture : IDisposable
{
    private PurchaseOrderFulfillmentFixture()
    {
    }

    public ClientApiTestDb Db { get; } = new();

    public MutableTimeProvider Clock { get; } = new(1_800_000_000);

    public PurchaseOrderFulfillmentKeyPair Keys { get; private set; } = null!;

    public FakeGameServerHandler GameServer { get; private set; } = null!;

    public PurchaseOrderContractOptions Options { get; private set; } = null!;

    public long ApplicationId => Db.TestApplication.Id;

    public static async Task<PurchaseOrderFulfillmentFixture> CreateAsync(string kid = "test-kid", long skewSeconds = 300)
    {
        var keys = PurchaseOrderFulfillmentCryptography.CreateKeyPair();
        var clock = new MutableTimeProvider(1_800_000_000);
        var options = new PurchaseOrderContractOptions
        {
            CursorSigningKeys = { PurchaseOrderTestContext.CursorKey },
            FulfillmentRetrySeconds = new[] { 5, 30, 120, 600, 3600 },
            FulfillmentReviewAfterSeconds = 86400,
            FulfillmentLeaseSeconds = 60,
        };
        var fixture = new PurchaseOrderFulfillmentFixture { Keys = keys, Options = options };
        fixture.GameServer = new FakeGameServerHandler(fixture.Clock, new Dictionary<string, string> { [kid] = keys.PublicKeyPem }, skewSeconds);
        await PurchaseOrderTestContext.SeedAsync(fixture.Db);
        options.FulfillmentTargets.Add(new PurchaseOrderFulfillmentTargetOptions
        {
            ApplicationId = fixture.ApplicationId,
            AreaId = 0,
            Environment = PurchaseOrderEnvironment.Sandbox,
            Kid = kid,
            PrivateKeyPem = keys.PrivateKeyPem,
        });
        fixture.GameServer.ExpectedTarget = PurchaseOrderFulfillmentProtocol.BuildTarget(fixture.ApplicationId, PurchaseOrderTestContext.AreaId, PurchaseOrderEnvironment.Sandbox);
        return fixture;
    }

    public PurchaseOrderFulfillmentDispatcher CreateDispatcher(string workerId = "worker-a")
    {
        return new PurchaseOrderFulfillmentDispatcher(Db.MainDb,
            new PurchaseOrderFulfillmentClient(new ClientApiTestHttpClientFactory(GameServer), Options, Clock), Options, Clock);
    }

    public PurchaseOrderPaymentService CreatePaymentService()
    {
        return new PurchaseOrderPaymentService(Db.MainDb, Clock);
    }

    public async Task<GamePurchaseOrderEntity> CreateOrderAsync(long amountMinor = 12800, string productId = "100121", string offerKey = "offer_AdvancedBattlePass", string? seasonId = "season-2026")
    {
        var controller = PurchaseOrderTestContext.CreateController(Db, clock: Clock);
        var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(
            PurchaseOrderTestContext.Create(clientRequestId: "00000000-0000-4000-8000-" + Guid.NewGuid().ToString("N").Substring(0, 12), productId: productId, offerKey: offerKey, seasonId: seasonId))));
        var publicId = data.GetProperty("OrderId").GetString();
        return await Db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.PublicOrderId == publicId);
    }

    public async Task<GamePurchaseOrderEntity> CreatePaidOrderAsync(long amountMinor = 12800)
    {
        var order = await CreateOrderAsync(amountMinor);
        await CreatePaymentService().ConfirmPaidAsync(ApplicationId, PurchaseOrderEnvironment.Sandbox, Fact(order, amountMinor));
        return await ReloadAsync(order);
    }

    public Task<GamePurchaseOrderEntity> ReloadAsync(GamePurchaseOrderEntity order)
    {
        return Db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.Id == order.Id);
    }

    public Task<GamePurchaseOrderFulfillmentEntity> IntentAsync(GamePurchaseOrderEntity order)
    {
        return Db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().SingleAsync(row => row.PurchaseOrderId == order.Id);
    }

    public static PurchaseOrderPaymentFact Fact(GamePurchaseOrderEntity order, long? amountMinor = null, string? transactionId = null)
    {
        return new PurchaseOrderPaymentFact
        {
            Channel = order.Channel,
            MerchantScope = order.MerchantScope,
            OutTradeNo = order.PublicOrderId,
            ProviderTransactionId = transactionId ?? "txn-" + order.PublicOrderId,
            AmountMinor = amountMinor ?? order.AmountMinor,
            Currency = order.Currency,
            PaidAt = 1_800_000_100,
        };
    }

    public void Dispose()
    {
        Db.Dispose();
    }
}
