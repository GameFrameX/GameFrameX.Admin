using System.Text.Json;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连建单契约：权威目录定价、作用域绑定、零游戏服访问与渠道不可用时的失败闭合。
/// </summary>
public sealed class PurchaseOrderCreateTests
{
    [Theory]
    [InlineData(null, "release")]
    [InlineData(false, "release")]
    [InlineData(true, "sandbox")]
    public async Task OnlyTrustedTrue_SelectsSandboxAndExistingOrderRetainsOriginalEnvironment(bool? flag, string expected)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var role = await db.MainDb.Queryable<GameRoleEntity>().SingleAsync(x => x.Id == PurchaseOrderTestContext.PlayerId);
            role.IsSandbox = flag;
            await db.MainDb.Updateable(role).ExecuteCommandAsync();
            var request = PurchaseOrderTestContext.Create(db.TestApplication.Id);
            PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request));
            role.IsSandbox = flag != true;
            await db.MainDb.Updateable(role).ExecuteCommandAsync();
            Assert.Equal(expected, (await db.MainDb.Queryable<GameOrderEntity>().SingleAsync()).Environment);
        }
    }

    [Theory]
    [InlineData("100121")]
    [InlineData("100122")]
    public async Task U2AffectedBattlePass_NewOrderIsRejectedBeforePersistenceOrPayload(string productId)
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

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: productId));

            Assert.Equal((int)PurchaseOrderErrorCode.PurchasePaused, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(0, provider.Calls);
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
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

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100122"));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(1, provider.Calls);
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task U2AffectedBattlePass_NewAttemptWithExistingPendingOrderDoesNotMintAnotherPayload()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });
            var request = PurchaseOrderTestContext.Create(db.TestApplication.Id);
            var original = await controller.CreateOrder(request);
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(original)));
            Assert.Equal(1, provider.Calls);
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();

            var attempt = await controller.CreateOrder(request);

            Assert.Equal((int)PurchaseOrderErrorCode.PurchasePaused, ClientApiResultReader.Code(ClientApiResultReader.Read(attempt)));
            Assert.Equal(1, provider.Calls);
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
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
                PurchaseOrderTestContext.Create(db.TestApplication.Id))));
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
            var reply = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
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
            var policy = await db.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            if (season == "future")
            {
                policy.SeasonStartAt = 1_800_000_001;
            }
            else
            {
                policy.SeasonEndAt = 1_800_000_000;
            }
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var controller = PurchaseOrderTestContext.CreateController(db, clock: new MutableTimeProvider(1_800_000_000));
            var reply = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task AlreadyOwnedSeason_RejectsSecondPurchase()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var id = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));
            await db.MainDb.Updateable<GameOrderEntity>().SetColumns(row => new GameOrderEntity {
                PaymentState = PurchaseOrderPaymentState.Paid, DeliveryState = PurchaseOrderDeliveryState.Settled
            }).Where(row => row.OrderId == id).ExecuteCommandAsync();
            var next = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100122"));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ClientApiResultReader.Read(next)));
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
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

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id));

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.StartsWith("PO", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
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
                PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100122"))));

            Assert.Equal(19800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal("offer_AdvancedBattlePassAndLevels", data.GetProperty("OfferKey").GetString());
        }
    }

    [Fact]
    public async Task CreateOrder_UnknownProduct_ReturnsOfferUnavailable_WithoutOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "999999")));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_MultiMappedProduct_RejectsAmbiguousOffers()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var ambiguous = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100300")));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ambiguous));
            Assert.Empty(await db.MainDb.Queryable<GameOrderEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_OffSaleOffer_ReturnsOfferUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100200")));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_UsesEffectiveCatalogVersion()
    {
        using (var database = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(database);
            var controller = PurchaseOrderTestContext.CreateController(database);
            var policy = await database.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            policy.CatalogVersion = PurchaseOrderTestContext.ReleaseCatalogVersion;
            policy.BattlePassSeason = "season-active";
            var catalog = await database.MainDb.Queryable<GameOrderCatalogEntity>()
                .SingleAsync(row => row.CatalogVersion == policy.CatalogVersion);
            catalog.Content = catalog.Content.Replace("\"amountMinor\": 12800", "\"amountMinor\": 12900")
                .Replace("\"extraLevels\": 0", "\"extraLevels\": 3");
            catalog.Digest = PurchaseOrderCatalogDocument.Parse(catalog.Content).Digest;
            await database.MainDb.Updateable(catalog).ExecuteCommandAsync();
            await database.MainDb.Updateable(policy).ExecuteCommandAsync();

            var result = await controller.CreateOrder(PurchaseOrderTestContext.Create(database.TestApplication.Id));
            Assert.Equal(policy.CatalogVersion, result.Data.CatalogVersion);
            var order = Assert.Single(await database.MainDb.Queryable<GameOrderEntity>().ToListAsync());
            Assert.Equal(policy.CatalogVersion, order.CatalogVersion);
            Assert.Equal(policy.BattlePassSeason, order.SeasonId);
            Assert.Equal(12900u, order.Amount);
            using (var grant = JsonDocument.Parse(order.Content))
            {
                Assert.Equal(3, grant.RootElement.GetProperty("extraLevels").GetInt32());
            }
        }
    }

    [Fact]
    public async Task CreateOrder_OncePerSeasonOffer_RejectsInFlightExclusiveTier_ButAllowsAfterClose()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id));
            var secondTier = PurchaseOrderTestContext.Create(db.TestApplication.Id,
                productId: "100122");

            var blocked = ClientApiResultReader.Read(await controller.CreateOrder(secondTier));
            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(blocked));

            var pending = await db.MainDb.Queryable<GameOrderEntity>().SingleAsync();
            pending.PaymentState = PurchaseOrderPaymentState.ClosedUnpaid;
            await db.MainDb.Updateable(pending).ExecuteCommandAsync();
            var allowed = ClientApiResultReader.Read(await controller.CreateOrder(secondTier));
            Assert.Equal(0, ClientApiResultReader.Code(allowed));
        }
    }

    [Fact]
    public async Task RepeatablePurchaseResubmittedAfterLostResponseCreatesIndependentOrders()
    {
        using var db = new ClientApiTestDb();
        await PurchaseOrderTestContext.SeedAsync(db);
        var controller = PurchaseOrderTestContext.CreateController(db);
        var request = PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100001");
        // 首次提交后调用方未接收回包，再次发送相同内容应得到新的服务端订单。
        await controller.CreateOrder(request);
        var next = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(request));
        var rows = await db.MainDb.Queryable<GameOrderEntity>().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows.Select(row => row.OrderId).Distinct().Count());
        Assert.Contains(rows, row => row.OrderId == next);
        Assert.Equal(2, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
    }

    [Fact]
    public async Task CreateOrder_RepeatableOffer_AllowsParallelIntents()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var first = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));
            var second = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));

            Assert.NotEqual(first, second);
            Assert.All(await db.MainDb.Queryable<GameOrderEntity>().ToListAsync(), order =>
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
    public async Task CreateOrder_SeasonRequiredOffer_WithoutConfiguredSeason_RejectsOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var policy = await db.MainDb.Queryable<GamePurchaseOrderPolicyEntity>().SingleAsync();
            policy.BattlePassSeason = "";
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)PurchaseOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ForeignRole_RejectsUntrustedEnvironment()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, playerId: "3003")));

            Assert.Equal((int)PaymentErrorCode.PaymentEnvironmentMismatch, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_RoleAreaMismatch_ReturnsScopeMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, areaId: "2002")));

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

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, areaId: "2003", playerId: "3001")));

            Assert.Equal((int)PurchaseOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bearer not-a-token")]
    public async Task CreateOrder_UsesApplicationSignatureWithoutPlayerToken(string authorization)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            controller.HttpContext.Request.Headers.Authorization = authorization;
            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal(0, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotAllowedByPolicy_ReturnsChannelUnavailable_WithoutOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, channel: "apple")));

            Assert.Equal((int)PurchaseOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotInCatalog_ReturnsChannelUnavailable()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, new[] { new FakePurchasePaymentPayloadProvider("sandbox") });

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, channel: "sandbox")));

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

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)PurchaseOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            var orderId = ClientApiResultReader.Data(root).GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString();
            Assert.StartsWith("PO", orderId);
            var saved = Assert.Single(await db.MainDb.Queryable<GameOrderEntity>().ToListAsync());
            Assert.Equal(orderId, saved.OrderId);
            Assert.Equal(PurchaseOrderPaymentState.PendingPayment, saved.PaymentState);

            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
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

            var created = await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id));
            await controller.QueryOrder(new QueryPurchaseOrderRequest
            {
                ProtocolVersion = PurchaseOrderProtocolVersion.Current,
                PlayerId = "3001",
                AreaId = "2001",
                OrderId = PurchaseOrderTestContext.OrderIdOf(created),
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
    public async Task CreateOrder_WritesSingleGameOrderRow_AndImmutableGrantSnapshot()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));

            var gameOrder = await db.MainDb.Queryable<GameOrderEntity>().SingleAsync();
            Assert.Equal(orderId, gameOrder.OrderId);
            Assert.Equal(OrderStatusEnum.Unpaid, gameOrder.Status);
            Assert.Equal(12800u, gameOrder.Amount);
            Assert.Equal("100121", gameOrder.ProductId);
            Assert.Equal("wechatminigame", gameOrder.PayChannel);
            Assert.Equal("1001", gameOrder.AccountId);
            Assert.Equal("3001", gameOrder.PlayerId);
            Assert.Equal(db.TestApplication.Id, gameOrder.ApplicationId);
            Assert.Equal("premiumBattlepass", gameOrder.ExclusivityGroup);
            Assert.Equal("season-2026", gameOrder.SeasonId);
            Assert.Contains("\"extraLevels\":0", gameOrder.Content);
            Assert.Equal(64, gameOrder.GrantDigest.Length);
        }
    }

    [Fact]
    public void CreateOrder_ExcludesRetiredVersionFromRequestAndIntent()
    {
        var request = PurchaseOrderTestContext.Create(1);
        Assert.DoesNotContain("ProtocolVersion", JsonSerializer.Serialize(request), StringComparison.OrdinalIgnoreCase);
        Assert.Null(typeof(CreateOrderRequest).GetProperty("ProtocolVersion"));
        Assert.Null(typeof(PurchaseOrderIntent).GetProperty("ProtocolVersion"));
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

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id, playerId: playerId, areaId: areaId)));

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

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));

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

            var root = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(db.TestApplication.Id)));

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
            var inArea = PurchaseOrderTestContext.Create(db.TestApplication.Id, playerId: "3002", areaId: "2002");

            var accepted = ClientApiResultReader.Read(await controller.CreateOrder(inArea));
            Assert.Equal(0, ClientApiResultReader.Code(accepted));
            Assert.Equal(PurchaseOrderTestContext.AreaCatalogVersion,
                ClientApiResultReader.Data(accepted).GetProperty("CatalogVersion").GetString());
            Assert.Equal(PurchaseOrderTestContext.AreaCatalogVersion, Assert.Single(await db.MainDb.Queryable<GameOrderEntity>().ToListAsync()).CatalogVersion);
        }
    }

}
