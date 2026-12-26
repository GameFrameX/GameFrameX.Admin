using GameFrameX.Client.Api.Integrations.Payment;
using System.Text.Json;
using GameFrameX.Client.Api.GameOrder;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连订单契约的测试夹具：权威目录、按应用/区发布的协议开关、可控时钟与假支付载荷提供者。
/// </summary>
internal static class PurchaseOrderTestContext
{
    internal const string CatalogVersion = "catalog-test-v1";
    internal const string ReleaseCatalogVersion = "catalog-test-v2";
    internal const string AreaCatalogVersion = "catalog-test-v3";
    internal const long AreaId = 2001;
    internal const long OtherAreaId = 2002;
    internal const long ForeignAreaId = 2003;
    internal const long PlayerId = 3001;
    internal const long OtherAreaPlayerId = 3002;
    internal const long ForeignPlayerId = 3003;
    internal const long UserId = 1001;
    internal const long ForeignUserId = 1002;
    internal const string CursorKey = "purchase-order-cursor-test-key-0123456789abcdef";

    /// <summary>双档战令、一种可重复购买货币、一个停售商品和一个需 offerKey 消歧的多映射商品。</summary>
    internal static readonly string CatalogContent = @"
{
  ""catalogVersion"": ""catalog-test-v1"",
  ""applicationCode"": ""fixture"",
  ""currency"": ""CNY"",
  ""items"": [
    { ""productId"": ""100121"", ""offerKey"": ""offer_AdvancedBattlePass"", ""productType"": ""battlepassPremium"", ""priceTierId"": ""1014"",
      ""amountMinor"": 12800, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": false, ""oncePerSeason"": true,
      ""seasonRequired"": true, ""selectionKeys"": [], ""exclusivityGroup"": ""premiumBattlepass"", ""status"": ""onSale"",
      ""grantSpec"": { ""rewardType"": ""offerPremiumBattlepass"", ""battlepassTypeId"": ""normal"", ""tier"": ""advanced"", ""extraLevels"": 0 } },
    { ""productId"": ""100122"", ""offerKey"": ""offer_AdvancedBattlePassAndLevels"", ""productType"": ""battlepassPremium"", ""priceTierId"": ""1018"",
      ""amountMinor"": 19800, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": false, ""oncePerSeason"": true,
      ""seasonRequired"": true, ""selectionKeys"": [], ""exclusivityGroup"": ""premiumBattlepass"", ""status"": ""onSale"",
      ""grantSpec"": { ""rewardType"": ""offerPremiumBattlepass"", ""battlepassTypeId"": ""normal"", ""tier"": ""advanced"", ""extraLevels"": 7 } },
    { ""productId"": ""100001"", ""offerKey"": ""offer_Currency"", ""productType"": ""currency"", ""priceTierId"": ""1001"",
      ""amountMinor"": 600, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": true, ""oncePerSeason"": false,
      ""seasonRequired"": false, ""selectionKeys"": [], ""status"": ""onSale"",
      ""grantSpec"": { ""rewardType"": ""offerCurrency"", ""currencyId"": 2, ""currencyAmount"": 60 } },
    { ""productId"": ""100200"", ""offerKey"": ""offer_OffSale"", ""productType"": ""currency"", ""priceTierId"": ""1001"",
      ""amountMinor"": 600, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": true, ""oncePerSeason"": false,
      ""seasonRequired"": false, ""selectionKeys"": [], ""status"": ""offSale"",
      ""grantSpec"": { ""rewardType"": ""offerCurrency"", ""currencyId"": 2, ""currencyAmount"": 60 } },
    { ""productId"": ""100300"", ""offerKey"": ""offer_AmbiguousA"", ""productType"": ""currency"", ""priceTierId"": ""1001"",
      ""amountMinor"": 600, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": true, ""oncePerSeason"": false,
      ""seasonRequired"": false, ""selectionKeys"": [], ""status"": ""onSale"",
      ""grantSpec"": { ""rewardType"": ""offerCurrency"", ""currencyId"": 2, ""currencyAmount"": 60 } },
    { ""productId"": ""100300"", ""offerKey"": ""offer_AmbiguousB"", ""productType"": ""currency"", ""priceTierId"": ""1002"",
      ""amountMinor"": 1800, ""currency"": ""CNY"", ""channels"": [""wechatminigame""], ""repeatable"": true, ""oncePerSeason"": false,
      ""seasonRequired"": false, ""selectionKeys"": [], ""status"": ""onSale"",
      ""grantSpec"": { ""rewardType"": ""offerCurrency"", ""currencyId"": 2, ""currencyAmount"": 180 } }
  ]
}";

    internal static async Task SeedAsync(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameOrderEntity), typeof(GamePurchaseOrderPageSnapshotEntity), typeof(GameAppPackageEntity));
        db.SeedAreaClassify(10);
        db.SeedArea(AreaId, 10);
        db.SeedArea(OtherAreaId, 10);
        db.SeedRole(PlayerId, UserId, AreaId, isSandbox: true);
        db.SeedRole(OtherAreaPlayerId, UserId, OtherAreaId);
        db.SeedUser(ForeignUserId, "player-" + ForeignUserId);
        db.SeedRole(ForeignPlayerId, ForeignUserId, AreaId);
        db.SeedApplication(8_000_000_002, "purchase-other");
        db.SeedAreaClassify(20, 8_000_000_002);
        db.SeedArea(ForeignAreaId, 20);
        await PublishCatalogAsync(db, CatalogVersion);
        await PublishCatalogAsync(db, ReleaseCatalogVersion);
        await PublishCatalogAsync(db, AreaCatalogVersion);
        db.InitBusinessTables(typeof(GamePurchaseOrderPolicyEntity));
        db.MainDb.Insertable(new GamePurchaseOrderPolicyEntity
        {
            Id = 910001,
            ApplicationId = db.TestApplication.Id,
            AreaId = 0,
            IsContractEnabled = true,
            Environment = PurchaseOrderEnvironment.Sandbox,
            CatalogVersion = CatalogVersion,
            AllowedChannels = "wechatminigame,sandbox",
            OrderPayableSeconds = 1800,
            BattlePassSeason = "season-2026",
            SeasonStartAt = 1_700_000_000,
            SeasonEndAt = 1_900_000_000,
        }).ExecuteCommand();
    }

    internal static async Task PublishCatalogAsync(ClientApiTestDb db, string catalogVersion, bool enabled = true, long? applicationId = null)
    {
        var content = catalogVersion == CatalogVersion ? CatalogContent : CatalogContent.Replace(CatalogVersion, catalogVersion);
        await new PurchaseOrderCatalogPublisher(db.MainDb).PublishAsync(applicationId ?? db.TestApplication.Id, content);
        if (!enabled)
        {
            db.MainDb.Updateable<GameOrderCatalogEntity>()
                .SetColumns(row => row.Status == PurchaseOrderCatalogStatus.Disabled)
                .Where(row => row.ApplicationId == (applicationId ?? db.TestApplication.Id) && row.CatalogVersion == catalogVersion)
                .ExecuteCommand();
        }
    }

    internal static GameOrderController CreateController(
        ClientApiTestDb db,
        IEnumerable<IPurchasePaymentPayloadProvider>? payloadProviders = null,
        TimeProvider? clock = null,
        ClientApiRecordingHttpHandler? http = null,
        PurchaseOrderContractOptions? options = null,
        long userId = UserId)
    {
        var handler = http ?? new ClientApiRecordingHttpHandler();
        // 直连下单的分包：会话绑定与请求体都指向它。
        db.SeedPackage(CommerceTestContext.PackageId, "purchase.fixture");
        if (db.MainDb.CurrentConnectionConfig.DbType == global::SqlSugar.DbType.PostgreSQL &&
            !db.MainDb.Queryable<GamePaymentConfigVersionEntity>().Any(v => v.Id == 801))
        {
            foreach (var id in new long[] { 801, 802 })
            {
                var config = new GamePaymentConfigEntity { Id = id + 100, ApplicationId = db.TestApplication.Id,
                    PackageId = CommerceTestContext.PackageId, PayChannel = "wechatminigame", IsSandbox = id == 801,
                    ConfigJson = "fixture", Remark = "" };
                db.MainDb.Insertable(config).ExecuteCommand();
                db.MainDb.Insertable(new GamePaymentConfigVersionEntity { Id = id, ApplicationId = config.ApplicationId,
                    ConfigId = config.Id, PackageId = config.PackageId, PayChannel = config.PayChannel, IsSandbox = config.IsSandbox,
                    VersionNumber = 1, ConfigJson = "fixture", MerchantFingerprint = "fixture" }).ExecuteCommand();
                db.MainDb.Updateable<GamePaymentConfigEntity>().SetColumns(c => c.CurrentVersionId == id)
                    .Where(c => c.Id == config.Id).ExecuteCommand();
            }
        }
        var controller = new GameOrderController(
            db.Repository<GameOrderEntity>(), db.Repository<GameRoleEntity>(), new HttpClient(handler, false),
            new GameFrameX.Application.CommerceCenter.GameOrder.GameOrderShipService(db.MainDb, new ClientApiTestHttpClientFactory(handler)),
            null!, null!, null!,
            payloadProviders ?? new IPurchasePaymentPayloadProvider[] { new FakePurchasePaymentPayloadProvider() },
            Options.Create(options ?? new PurchaseOrderContractOptions { CursorSigningKeys = { CursorKey } }),
            clock ?? TimeProvider.System,
            new ClientApiTestHttpClientFactory(handler),
            new GameFrameX.Payment.WechatMiniGame.WeChatMiniGameOptionsProvider(new PurchaseOrderContractOptions
            {
                WeChatMiniGames = { WeChatMiniGameDeliveryTests.Options("sandbox", db.TestApplication.Id),
                    WeChatMiniGameDeliveryTests.Options("release", db.TestApplication.Id) }
            }), new PurchaseOrderPaymentService(db.MainDb, clock ?? TimeProvider.System));
        PlayerBusinessTestContext.Attach(controller, db, userId, packageId: CommerceTestContext.PackageId);
        return controller;
    }

    internal static CreateOrderRequest Create(
        long applicationId,
        string productId = "100121",
        string channel = "wechatminigame",
        string playerId = "3001",
        string areaId = "2001",
        string accountId = "1001")
    {
        return new CreateOrderRequest
        {
            AppId = applicationId,
            AccountId = accountId,
            PlayerId = playerId,
            AreaId = areaId,
            ProductId = productId,
            Channel = channel,
            PackageId = CommerceTestContext.PackageId,
        };
    }

    internal static string OrderIdOf(HttpJsonResultData<CreateOrderResponse> result)
    {
        var data = ClientApiResultReader.Data(ClientApiResultReader.Read(result));
        return data.GetProperty("OrderId").GetString()!;
    }

}
