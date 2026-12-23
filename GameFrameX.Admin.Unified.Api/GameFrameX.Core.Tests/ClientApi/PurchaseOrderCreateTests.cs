using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连建单契约：权威目录定价、原请求键幂等、作用域绑定、零游戏服访问与渠道不可用时的失败闭合。
/// </summary>
public sealed class PurchaseOrderCreateTests
{
    [Theory]
    [InlineData(null, "release")]
    [InlineData(false, "release")]
    [InlineData(true, "sandbox")]
    public async Task OnlyTrustedTrue_SelectsSandboxAndReplayRetainsOriginalEnvironment(bool? flag, string expected)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var role = await db.MainDb.Queryable<GameRoleEntity>().SingleAsync(x => x.Id == PurchaseOrderTestContext.PlayerId);
            role.IsSandbox = flag;
            await db.MainDb.Updateable(role).ExecuteCommandAsync();
            var request = PurchaseOrderTestContext.Create();
            var id = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request));
            role.IsSandbox = flag != true;
            await db.MainDb.Updateable(role).ExecuteCommandAsync();
            Assert.Equal(id, PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request)));
            Assert.Equal(expected, (await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync()).Environment);
        }
    }

    [Theory]
    [InlineData("100121", "offer_AdvancedBattlePass")]
    [InlineData("100122", "offer_AdvancedBattlePassAndLevels")]
    public async Task U2AffectedBattlePass_NewOrderIsRejectedBeforePersistenceOrPayload(string productId, string offerKey)
    {
        using (var db = new ClientApiTestDb())
        {
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            await PurchaseOrderTestContext.SeedAsync(db);
            await PurchaseOrderTestContext.PublishCatalogAsync(db, "catalog-v3");
            var policy = await db.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            policy.CatalogVersion = "catalog-v3";
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(productId: productId,
                offerKey: offerKey, catalogVersion: "catalog-v3", clientRequestId: OtherKeyId(productId == "100121" ? 21 : 22)));

            Assert.Equal((int)PurchaseOrderErrorCode.PurchasePaused, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(0, provider.Calls);
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task U2CandidateSku_DoesNotPauseOtherSandboxApplications()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            await PurchaseOrderTestContext.PublishCatalogAsync(db, "catalog-v3");
            var policy = await db.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            policy.CatalogVersion = "catalog-v3";
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(productId: "100122",
                offerKey: "offer_AdvancedBattlePassAndLevels", catalogVersion: "catalog-v3", clientRequestId: OtherKeyId(122)));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(1, provider.Calls);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task U2AffectedBattlePass_ReplayOfExistingPendingOrderDoesNotMintAnotherPayload()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });
            var request = PurchaseOrderTestContext.Create();
            var original = await controller.CreateOrder(request);
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(original)));
            Assert.Equal(1, provider.Calls);
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            var pending = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
            pending.CatalogVersion = "catalog-v3";
            await db.MainDb.Updateable(pending).ExecuteCommandAsync();

            var replay = await controller.CreateOrder(request);

            Assert.Equal((int)PurchaseOrderErrorCode.PurchasePaused, ClientApiResultReader.Code(ClientApiResultReader.Read(replay)));
            Assert.Equal(1, provider.Calls);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
            var replayData = ClientApiResultReader.Data(ClientApiResultReader.Read(replay));
            Assert.Equal(pending.PublicOrderId, replayData.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.True(!replayData.TryGetProperty("PayPayload", out var replayPayload) || replayPayload.ValueKind == JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task UniqueOffer_IsFrozenWhenCallerOmitsIt()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var reply = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(offerKey: ""))));
            Assert.Equal("offer_AdvancedBattlePass", reply.GetProperty("OfferKey").GetString());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingSeasonBoundary_RejectsOrder(bool missingStart)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var policy = await db.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            if (missingStart) { policy.SeasonStartAt = null; }
            else { policy.SeasonEndAt = null; }
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var controller = PurchaseOrderTestContext.CreateController(db, clock: new MutableTimeProvider(1_800_000_000));
            var reply = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("future")]
    [InlineData("closed")]
    public async Task CalendarRejectsUnavailableSeasonWithoutOpeningPayment(string season)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, clock: new MutableTimeProvider(1_800_000_000));
            var reply = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(seasonId: season)));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task AlreadyOwnedSeason_RejectsSecondPurchase()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var id = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            await db.MainDb.Updateable<GamePurchaseOrderEntity>().SetColumns(row => new GamePurchaseOrderEntity {
                PaymentState = PurchaseOrderPaymentState.Paid, DeliveryState = PurchaseOrderDeliveryState.Settled
            }).Where(row => row.PublicOrderId == id).ExecuteCommandAsync();
            var next = await controller.CreateOrder(PurchaseOrderTestContext.Create(clientRequestId: OtherKeyId(9),
                productId: "100122", offerKey: "offer_AdvancedBattlePassAndLevels"));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ClientApiResultReader.Read(next)));
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_UsesCatalogPrice_AndReturnsStringIdSnapshot()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create());

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.StartsWith("PO", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.Equal("00000000-0000-4000-8000-000000000001", data.GetProperty("ClientRequestId").GetString());
            Assert.Equal("3001", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.PlayerId)).GetString());
            Assert.Equal("2001", data.GetProperty("AreaId").GetString());
            Assert.Equal("100121", data.GetProperty("ProductId").GetString());
            Assert.Equal("offer_AdvancedBattlePass", data.GetProperty("OfferKey").GetString());
            Assert.Equal("wechatminigame", data.GetProperty("Channel").GetString());
            Assert.Equal("sandbox", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.Env)).GetString());
            Assert.Equal(12800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal("CNY", data.GetProperty("Currency").GetString());
            Assert.Equal(PurchaseOrderTestContext.CatalogVersion, data.GetProperty("CatalogVersion").GetString());
            Assert.Equal("pendingPayment", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
            Assert.Equal("none", data.GetProperty("DeliveryState").GetString());
            Assert.Equal("none", data.GetProperty("RefundState").GetString());
            Assert.Equal(JsonValueKind.Number, data.GetProperty("ExpiresAt").ValueKind);
            Assert.Equal(JsonValueKind.Number, data.GetProperty("UpdatedAt").ValueKind);
            Assert.Equal("fake-payload", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.PayPayload)).GetProperty("marker").GetString());
            Assert.Equal(JsonValueKind.Number, data.GetProperty("PayPayloadExpiresAt").ValueKind);
            Assert.False(data.TryGetProperty("ReceiptId", out _));
            Assert.False(data.TryGetProperty("EntitlementRevision", out _));
            Assert.Equal(1, provider.Calls);
        }
    }

    [Fact]
    public async Task CreateOrder_SecondTier_UsesItsOwnPrice()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100122", offerKey: "offer_AdvancedBattlePassAndLevels", clientRequestId: OtherKeyId(2)))));

            Assert.Equal(19800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal("offer_AdvancedBattlePassAndLevels", data.GetProperty("OfferKey").GetString());
        }
    }

    [Fact]
    public async Task CreateOrder_SameKeySamePayload_ReturnsSameOrder_WithoutDuplicate()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create();

            var first = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request));
            var second = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request));

            Assert.Equal(first, second);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_SameKeyDifferentPayload_ReturnsIntentConflict()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            await controller.CreateOrder(PurchaseOrderTestContext.Create());

            var root = ClientApiResultReader.Read(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100122", offerKey: "offer_AdvancedBattlePassAndLevels")));

            Assert.Equal((int)PurchaseOrderErrorCode.IntentConflict, ClientApiResultReader.Code(root));
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_TwentySequentialSameKey_CreatesSingleOrder_AndSinglePayableIntent()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create();

            var orderIds = new List<string>();
            for (var attempt = 0; attempt < 20; attempt++)
            {
                orderIds.Add(PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request)));
            }

            Assert.Single(orderIds.Distinct());
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_UnknownProduct_ReturnsOfferUnavailable_WithoutOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(productId: "999999", offerKey: "offer_Unknown")));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_MultiMappedProduct_RequiresOfferKey_AndPicksThatOffer()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var ambiguous = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(productId: "100300", offerKey: "")));
            var resolved = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100300", offerKey: "offer_AmbiguousB", clientRequestId: OtherKeyId(3), seasonId: null))));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ambiguous));
            Assert.Equal(1800, resolved.GetProperty("AmountMinor").GetInt64());
        }
    }

    [Fact]
    public async Task CreateOrder_OffSaleOffer_ReturnsOfferUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(productId: "100200", offerKey: "offer_OffSale")));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_CatalogVersionMismatch_ReturnsPriceChanged()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(catalogVersion: "catalog-stale")));

            Assert.Equal((int)PurchaseOrderErrorCode.PriceChanged, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_DisplayAmountHint_DiffersFromCatalog_ReturnsPriceChanged()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var mismatch = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(displayAmountMinor: 1)));
            var matched = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(displayAmountMinor: 12800))));

            Assert.Equal((int)PurchaseOrderErrorCode.PriceChanged, ClientApiResultReader.Code(mismatch));
            Assert.Equal(12800, matched.GetProperty("AmountMinor").GetInt64());
        }
    }

    [Fact]
    public async Task CreateOrder_OncePerSeasonOffer_RejectsInFlightExclusiveTier_ButAllowsAfterClose()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            await controller.CreateOrder(PurchaseOrderTestContext.Create());
            var secondTier = PurchaseOrderTestContext.Create(
                productId: "100122", offerKey: "offer_AdvancedBattlePassAndLevels", clientRequestId: OtherKeyId(4));

            var blocked = ClientApiResultReader.Read(await controller.CreateOrder(secondTier));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(blocked));

            var pending = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
            pending.PaymentState = PurchaseOrderPaymentState.ClosedUnpaid;
            await db.MainDb.Updateable(pending).ExecuteCommandAsync();
            var allowed = ClientApiResultReader.Read(await controller.CreateOrder(secondTier));
            Assert.Equal(0, ClientApiResultReader.Code(allowed));
        }
    }

    [Fact]
    public async Task CreateOrder_RepeatableOffer_AllowsParallelIntents()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var first = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null)));
            var second = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, clientRequestId: OtherKeyId(5))));

            Assert.NotEqual(first, second);
            Assert.All(await db.MainDb.Queryable<GamePurchaseOrderEntity>().ToListAsync(), order =>
            {
                Assert.Null(order.SeasonStartAt);
                Assert.Null(order.SeasonEndAt);
                Assert.Null(order.PaymentObservedAt);
                Assert.Null(order.ObservedChannelPaidAt);
                Assert.Null(order.PaymentReviewDueAt);
            });
        }
    }

    [Fact]
    public async Task CreateOrder_SeasonRequiredOffer_WithoutSeason_ReturnsInvalidRequest()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(seasonId: null)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ForeignRole_RejectsUntrustedEnvironment()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(playerId: "3003")));

            Assert.Equal((int)PaymentErrorCode.PaymentEnvironmentMismatch, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_RoleAreaMismatch_ReturnsScopeMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(areaId: "2002")));

            Assert.Equal((int)PurchaseOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_AreaOfOtherApplication_ReturnsScopeMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(areaId: "2003", playerId: "3001")));

            Assert.Equal((int)PurchaseOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_WithoutPlayerToken_ReturnsAuthExpired()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            controller.HttpContext.Request.Headers.Authorization = string.Empty;

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            Assert.Equal((int)PurchaseOrderErrorCode.AuthExpired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ExpiredPlayerToken_ReturnsAuthExpired()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            controller.HttpContext.Request.Headers.Authorization = "Bearer not-a-token";

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            Assert.Equal((int)PurchaseOrderErrorCode.AuthExpired, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotAllowedByPolicy_ReturnsChannelUnavailable_WithoutOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(channel: "apple")));

            Assert.Equal((int)PurchaseOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotInCatalog_ReturnsChannelUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { new FakePurchasePaymentPayloadProvider("sandbox") });

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(channel: "sandbox")));

            Assert.Equal((int)PurchaseOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_NoPayloadProviderForChannel_PersistsIntent_ReturnsChannelUnavailable_WithOrderId()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, Array.Empty<IPurchasePaymentPayloadProvider>());

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            Assert.Equal((int)PurchaseOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            var orderId = ClientApiResultReader.Data(root).GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString();
            Assert.StartsWith("PO", orderId);
            var saved = Assert.Single(await db.MainDb.Queryable<GamePurchaseOrderEntity>().ToListAsync());
            Assert.Equal(orderId, saved.PublicOrderId);
            Assert.Equal(PurchaseOrderPaymentState.PendingPayment, saved.PaymentState);

            // 渠道恢复后以原键重放：同一订单补回载荷，不产生第二笔可支付意图。
            var recoveredController = PurchaseOrderTestContext.CreateController(db);
            var replay = ClientApiResultReader.Data(ClientApiResultReader.Read(await recoveredController.CreateOrder(PurchaseOrderTestContext.Create())));
            Assert.Equal(orderId, replay.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.Equal(JsonValueKind.Object, replay.GetProperty(nameof(PurchaseOrderSnapshotResponse.PayPayload)).ValueKind);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_MakesNoGameServerOrChannelHttpRequests()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var http = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = PurchaseOrderTestContext.CreateController(db, http: http);

            await controller.CreateOrder(PurchaseOrderTestContext.Create());
            await controller.CreateOrder(PurchaseOrderTestContext.Create());
            await controller.QueryOrder(new QueryPurchaseOrderRequest
            {
                ProtocolVersion = PurchaseOrderProtocolVersion.Current,
                PlayerId = "3001",
                AreaId = "2001",
                OrderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create())),
                PackageId = CommerceTestContext.PackageId,
            });
            await controller.ListPendingOrders(new ListPendingPurchaseOrdersRequest
            {
                ProtocolVersion = PurchaseOrderProtocolVersion.Current,
                PlayerId = "3001",
                AreaId = "2001",
                Limit = 2,
                PackageId = CommerceTestContext.PackageId,
            });

            Assert.Empty(http.RequestPaths);
        }
    }

    [Fact]
    public async Task CreateOrder_ReplayAfterPayableExpiry_ReturnsSnapshot_WithoutPayPayload()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = PurchaseOrderTestContext.CreateController(db, clock: clock);
            var request = PurchaseOrderTestContext.Create();
            var created = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(request)));
            var expiresAt = created.GetProperty("ExpiresAt").GetInt64();
            Assert.Equal(1_800_000_000 + 1800, expiresAt);

            clock.AdvanceSeconds(1801);
            var replay = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.CreateOrder(request)));

            Assert.Equal(created.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString(), replay.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.Equal(JsonValueKind.Null, replay.GetProperty(nameof(PurchaseOrderSnapshotResponse.PayPayload)).ValueKind);
            Assert.Equal(JsonValueKind.Null, replay.GetProperty("PayPayloadExpiresAt").ValueKind);
            Assert.Equal("pendingPayment", replay.GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
        }
    }

    [Fact]
    public async Task CreateOrder_WritesLinkedGameOrderRow_AndImmutableGrantSnapshot()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            var purchase = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
            var gameOrder = await db.MainDb.Queryable<GameOrderEntity>().SingleAsync();
            Assert.Equal(gameOrder.Id, purchase.GameOrderId);
            Assert.Equal(orderId, gameOrder.OrderId);
            Assert.Equal(OrderStatusEnum.Unpaid, gameOrder.Status);
            Assert.Equal(12800u, gameOrder.Amount);
            Assert.Equal("100121", gameOrder.ProductId);
            Assert.Equal("wechatminigame", gameOrder.PayChannel);
            Assert.Equal("1001", gameOrder.AccountId);
            Assert.Equal("3001", gameOrder.PlayerId);
            Assert.Equal(db.TestApplication.Id, gameOrder.ApplicationId);
            Assert.Equal(64, purchase.IntentDigest.Length);
            Assert.Equal("premiumBattlepass", purchase.ExclusivityGroup);
            Assert.Equal("season-2026", purchase.SeasonId);
            Assert.Contains("\"extraLevels\":0", purchase.GrantSpecJson);
            Assert.Equal(64, purchase.GrantDigest.Length);
        }
    }

    [Fact]
    public async Task CreateOrder_ProtocolVersionMismatch_ReturnsProtocolMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = PurchaseOrderTestContext.Create();
            request.ProtocolVersion = "99";

            var root = ClientApiResultReader.Read(await controller.CreateOrder(request));

            Assert.Equal((int)PurchaseOrderErrorCode.ProtocolMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-uuid")]
    [InlineData("00000000-0000-4000-8000-00000000000")]
    public async Task CreateOrder_InvalidClientRequestId_ReturnsInvalidRequest(string clientRequestId)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(clientRequestId: clientRequestId)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData("3001", "abc")]
    [InlineData("3001", "02001")]
    [InlineData("+3001", "2001")]
    [InlineData("3001.0", "2001")]
    public async Task CreateOrder_NonCanonicalId_ReturnsInvalidRequest(string playerId, string areaId)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(playerId: playerId, areaId: areaId)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_PolicyDisabled_ReturnsNotConfigured()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>()
                .SetColumns(row => row.IsContractEnabled == false)
                .Where(row => row.Id == 910001)
                .ExecuteCommand();
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            Assert.Equal((int)PurchaseOrderErrorCode.NotConfigured, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_CatalogDisabled_ReturnsOfferUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            db.MainDb.Updateable<GameOrderCatalogEntity>()
                .SetColumns(row => row.Status == PurchaseOrderCatalogStatus.Disabled)
                .Where(row => row.CatalogVersion == PurchaseOrderTestContext.CatalogVersion)
                .ExecuteCommand();
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create()));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_AreaPolicy_OverridesApplicationDefault()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            db.MainDb.Insertable(new GamePurchaseOrderPolicyEntity
            {
                Id = 910002,
                ApplicationId = db.TestApplication.Id,
                AreaId = PurchaseOrderTestContext.OtherAreaId,
                IsContractEnabled = true,
                Environment = PurchaseOrderEnvironment.Sandbox,
                CatalogVersion = PurchaseOrderTestContext.AreaCatalogVersion,
                AllowedChannels = "wechatminigame",
                OrderPayableSeconds = 1800,
                BattlePassSeason = "season-2026",
                SeasonStartAt = 1_700_000_000,
                SeasonEndAt = 1_900_000_000,
            }).ExecuteCommand();
            var controller = PurchaseOrderTestContext.CreateController(db);
            var inArea = PurchaseOrderTestContext.Create(playerId: "3002", areaId: "2002", catalogVersion: PurchaseOrderTestContext.AreaCatalogVersion);

            var accepted = ClientApiResultReader.Read(await controller.CreateOrder(inArea));
            var stale = ClientApiResultReader.Read(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(playerId: "3002", areaId: "2002", catalogVersion: PurchaseOrderTestContext.CatalogVersion, clientRequestId: OtherKeyId(6))));

            Assert.Equal(0, ClientApiResultReader.Code(accepted));
            Assert.Equal(PurchaseOrderTestContext.AreaCatalogVersion,
                ClientApiResultReader.Data(accepted).GetProperty("CatalogVersion").GetString());
            Assert.Equal((int)PurchaseOrderErrorCode.PriceChanged, ClientApiResultReader.Code(stale));
        }
    }

    private static string OtherKeyId(int index)
    {
        return "00000000-0000-4000-8000-" + index.ToString("D12");
    }
}
