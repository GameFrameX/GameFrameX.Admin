using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连建单契约：权威目录定价、作用域绑定、零游戏服访问与渠道不可用时的失败闭合。
/// </summary>
public sealed class GamePlayerOrderCreateTests
{
    [Theory]
    [InlineData(null, "release")]
    [InlineData(false, "release")]
    [InlineData(true, "sandbox")]
    public async Task OnlyTrustedTrue_SelectsSandboxAndExistingOrderRetainsOriginalEnvironment(bool? flag, string expected)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().SingleAsync(x => x.Id == GamePlayerOrderTestContext.PlayerId);
            player.IsSandbox = flag;
            await db.MainDb.Updateable(player).ExecuteCommandAsync();
            var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id);
            GamePlayerOrderTestContext.OrderIdOf(await controller.Create(request));
            player.IsSandbox = flag != true;
            await db.MainDb.Updateable(player).ExecuteCommandAsync();
            Assert.Equal(expected, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync()).Environment);
        }
    }

    [Theory]
    [InlineData("100121")]
    [InlineData("100122")]
    public async Task JizhanluomaSandboxProduct_NewOrderIsCreatedAndGetsPayload(string productId)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            await GamePlayerOrderTestContext.SeedAsync(db);
            await GamePlayerOrderTestContext.PublishCatalogAsync(db, "catalog-v3");
            var policy = await db.MainDb.Queryable<GamePlayerOrderPolicyEntity>().SingleAsync();
            policy.CatalogVersion = "catalog-v3";
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = GamePlayerOrderTestContext.CreateController(db, new[] { provider });

            var result = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: productId));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(1, provider.Calls);
            var order = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
            Assert.Equal("sandbox", order.Environment);
            Assert.Equal(productId, order.ProductId);
        }
    }

    [Fact]
    public async Task UniqueOffer_IsFrozenWhenCallerOmitsIt()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var reply = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id))));
            Assert.Equal("offer_AdvancedBattlePass", reply.GetProperty("OfferKey").GetString());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingSeasonBoundary_RejectsOrder(bool missingStart)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var policy = await db.MainDb.Queryable<GamePlayerOrderPolicyEntity>().SingleAsync();
            if (missingStart) { policy.SeasonStartAt = null; }
            else { policy.SeasonEndAt = null; }
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var controller = GamePlayerOrderTestContext.CreateController(db, clock: new MutableTimeProvider(1_800_000_000));
            var reply = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("future")]
    [InlineData("closed")]
    public async Task CalendarRejectsUnavailableSeasonWithoutOpeningPayment(string season)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var policy = await db.MainDb.Queryable<GamePlayerOrderPolicyEntity>().SingleAsync();
            if (season == "future")
            {
                policy.SeasonStartAt = 1_800_000_001;
            }
            else
            {
                policy.SeasonEndAt = 1_800_000_000;
            }
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var controller = GamePlayerOrderTestContext.CreateController(db, clock: new MutableTimeProvider(1_800_000_000));
            var reply = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(reply));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task AlreadyOwnedSeason_RejectsSecondPurchase()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var id = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => new GamePlayerOrderEntity {
                Status = GamePlayerOrderStatusEnum.Shipped
            }).Where(row => row.OrderId == id).ExecuteCommandAsync();
            var next = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100122"));
            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ClientApiResultReader.Read(next)));
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_UsesCatalogPrice_AndReturnsStringIdSnapshot()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var provider = new FakePurchasePaymentPayloadProvider();
            var controller = GamePlayerOrderTestContext.CreateController(db, new[] { provider });

            var result = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.StartsWith("PO", data.GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString());
            Assert.Equal("3001", data.GetProperty(nameof(GamePlayerOrderQueryResponse.PlayerId)).GetString());
            Assert.Equal("2001", data.GetProperty("AreaId").GetString());
            Assert.Equal("100121", data.GetProperty("ProductId").GetString());
            Assert.Equal("offer_AdvancedBattlePass", data.GetProperty("OfferKey").GetString());
            Assert.Equal("wechatminigame", data.GetProperty("Channel").GetString());
            Assert.Equal("sandbox", data.GetProperty(nameof(GamePlayerOrderQueryResponse.Env)).GetString());
            Assert.Equal(12800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal("CNY", data.GetProperty("Currency").GetString());
            Assert.Equal(GamePlayerOrderTestContext.CatalogVersion, data.GetProperty("CatalogVersion").GetString());
            Assert.Equal((int)GamePlayerOrderStatusEnum.Unpaid, data.GetProperty(nameof(GamePlayerOrderQueryResponse.Status)).GetInt32());
            Assert.Equal(JsonValueKind.Number, data.GetProperty("ExpiresAt").ValueKind);
            Assert.Equal(JsonValueKind.Number, data.GetProperty("UpdatedAt").ValueKind);
            Assert.Equal("fake-payload", data.GetProperty(nameof(GamePlayerOrderQueryResponse.PayPayload)).GetProperty("marker").GetString());
            Assert.Equal(JsonValueKind.Number, data.GetProperty("PayPayloadExpiresAt").ValueKind);
            Assert.False(data.TryGetProperty("ReceiptId", out _));
            Assert.False(data.TryGetProperty("EntitlementRevision", out _));
            Assert.Equal(1, provider.Calls);
        }
    }

    [Fact]
    public async Task CreateOrder_SecondTier_UsesItsOwnPrice()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100122"))));

            Assert.Equal(19800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal("offer_AdvancedBattlePassAndLevels", data.GetProperty("OfferKey").GetString());
        }
    }

    [Fact]
    public async Task CreateOrder_UnknownProduct_ReturnsOfferUnavailable_WithoutOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "999999")));

            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_MultiMappedProduct_RejectsAmbiguousOffers()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var ambiguous = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100300")));

            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(ambiguous));
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_OffSaleOffer_ReturnsOfferUnavailable()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100200")));

            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_UsesEffectiveCatalogVersion()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(database);
            var controller = GamePlayerOrderTestContext.CreateController(database);
            var policy = await database.MainDb.Queryable<GamePlayerOrderPolicyEntity>().SingleAsync();
            policy.CatalogVersion = GamePlayerOrderTestContext.ReleaseCatalogVersion;
            policy.BattlePassSeason = "season-active";
            var catalog = await database.MainDb.Queryable<GamePlayerOrderCatalogEntity>()
                .SingleAsync(row => row.CatalogVersion == policy.CatalogVersion);
            catalog.Content = catalog.Content.Replace("\"amountMinor\": 12800", "\"amountMinor\": 12900")
                .Replace("\"count\": 1", "\"count\": 3");
            catalog.Digest = GamePlayerOrderCatalogDocument.Parse(catalog.Content).Digest;
            await database.MainDb.Updateable(catalog).ExecuteCommandAsync();
            await database.MainDb.Updateable(policy).ExecuteCommandAsync();

            var result = await controller.Create(GamePlayerOrderTestContext.Create(database.TestApplication.Id));
            Assert.Equal(policy.CatalogVersion, result.Data.CatalogVersion);
            var order = Assert.Single(await database.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
            Assert.Equal(policy.CatalogVersion, order.CatalogVersion);
            Assert.Equal(policy.BattlePassSeason, order.SeasonId);
            Assert.Equal(12900u, order.Amount);
            using (var grant = JsonDocument.Parse(order.Content))
            {
                // 目录的 grantSpec 是奖励快照：订单内容原样冻结建单时的道具明细。
                Assert.Equal(3, grant.RootElement.GetProperty("rewardsItem")[0].GetProperty("count").GetInt32());
            }
        }
    }

    [Fact]
    public async Task CreateOrder_OncePerSeasonOffer_RejectsInFlightExclusiveTier_ButAllowsAfterClose()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));
            var secondTier = GamePlayerOrderTestContext.Create(db.TestApplication.Id,
                productId: "100122");

            var blocked = ClientApiResultReader.Read(await controller.Create(secondTier));
            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(blocked));

            var pending = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            pending.Status = GamePlayerOrderStatusEnum.Voided;
            await db.MainDb.Updateable(pending).ExecuteCommandAsync();
            var allowed = ClientApiResultReader.Read(await controller.Create(secondTier));
            Assert.Equal(0, ClientApiResultReader.Code(allowed));
        }
    }

    [Fact]
    public async Task RepeatablePurchaseResubmittedAfterLostResponseCreatesIndependentOrders()
    {
        using var db = ClientApiTestDb.CreatePostgres();
        await GamePlayerOrderTestContext.SeedAsync(db);
        var controller = GamePlayerOrderTestContext.CreateController(db);
        var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001");
        // 首次提交后调用方未接收回包，再次发送相同内容应得到新的服务端订单。
        await controller.Create(request);
        var next = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(request));
        var rows = await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows.Select(row => row.OrderId).Distinct().Count());
        Assert.Contains(rows, row => row.OrderId == next);
        Assert.Equal(2, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
    }

    [Fact]
    public async Task CreateOrder_RepeatableOffer_AllowsParallelIntents()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var first = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));
            var second = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));

            Assert.NotEqual(first, second);
            Assert.All(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync(), order =>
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
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var policy = await db.MainDb.Queryable<GamePlayerOrderPolicyEntity>().SingleAsync();
            policy.BattlePassSeason = "";
            await db.MainDb.Updateable(policy).ExecuteCommandAsync();
            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ForeignPlayer_RejectsUntrustedEnvironment()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, playerId: "3003")));

            Assert.Equal((int)PaymentErrorCode.PaymentEnvironmentMismatch, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_PlayerAreaMismatch_ReturnsScopeMismatch()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, areaId: "2002")));

            Assert.Equal((int)GamePlayerOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_AreaOfOtherApplication_ReturnsScopeMismatch()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, areaId: "2003", playerId: "3001")));

            Assert.Equal((int)GamePlayerOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bearer not-a-token")]
    public async Task CreateOrder_UsesApplicationSignatureWithoutPlayerToken(string authorization)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            controller.HttpContext.Request.Headers.Authorization = authorization;
            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal(0, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotAllowedByPolicy_ReturnsChannelUnavailable_WithoutOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, channel: "apple")));

            Assert.Equal((int)GamePlayerOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_ChannelNotInCatalog_ReturnsChannelUnavailable()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, new[] { new FakePurchasePaymentPayloadProvider("sandbox") });

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, channel: "sandbox")));

            Assert.Equal((int)GamePlayerOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_NoPayloadProviderForChannel_PersistsIntent_ReturnsChannelUnavailable_WithOrderId()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, Array.Empty<IPurchasePaymentPayloadProvider>());

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)GamePlayerOrderErrorCode.ChannelUnavailable, ClientApiResultReader.Code(root));
            var orderId = ClientApiResultReader.Data(root).GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString();
            Assert.StartsWith("PO", orderId);
            var saved = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
            Assert.Equal(orderId, saved.OrderId);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, saved.Status);

            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task CreateOrder_MakesNoGameServerOrChannelHttpRequests()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var http = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var controller = GamePlayerOrderTestContext.CreateController(db, http: http);

            var created = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));
            await controller.QueryOrder(new GamePlayerOrderQueryRequest
            {
                PlayerId = "3001",
                AreaId = "2001",
                OrderId = GamePlayerOrderTestContext.OrderIdOf(created),
                PackageId = CommerceTestContext.PackageId,
            });
            await controller.ListPendingOrders(new GamePlayerOrderListPendingRequest
            {
                PlayerId = "3001",
                AreaId = "2001",
                Limit = 2,
                PackageId = CommerceTestContext.PackageId,
            });

            Assert.Empty(http.RequestPaths);
        }
    }

    [Fact]
    public async Task CreateOrder_WritesSingleGamePlayerOrderRow_AndImmutableGrantSnapshot()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));

            var gamePlayerOrder = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            Assert.Equal(orderId, gamePlayerOrder.OrderId);
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, gamePlayerOrder.Status);
            Assert.Equal(12800u, gamePlayerOrder.Amount);
            Assert.Equal("100121", gamePlayerOrder.ProductId);
            Assert.Equal("wechatminigame", gamePlayerOrder.PayChannel);
            Assert.Equal("1001", gamePlayerOrder.AccountId);
            Assert.Equal("3001", gamePlayerOrder.PlayerId);
            Assert.Equal(db.TestApplication.Id, gamePlayerOrder.ApplicationId);
            Assert.Equal("premiumBattlepass", gamePlayerOrder.ExclusivityGroup);
            Assert.Equal("season-2026", gamePlayerOrder.SeasonId);
            // 订单内容是建单时冻结的奖励快照（规范化 JSON）。
            Assert.Contains("\"rewardsItem\":[{\"count\":1,\"id\":9101", gamePlayerOrder.Content);
            Assert.Equal(GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment.FulfillmentItems.CanonicalDigest(gamePlayerOrder.Content), gamePlayerOrder.GrantDigest);
        }
    }

    [Theory]
    [InlineData("3001", "abc")]
    [InlineData("3001", "02001")]
    [InlineData("+3001", "2001")]
    [InlineData("3001.0", "2001")]
    public async Task CreateOrder_NonCanonicalId_ReturnsInvalidRequest(string playerId, string areaId)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id, playerId: playerId, areaId: areaId)));

            Assert.Equal((int)GamePlayerOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_PolicyDisabled_ReturnsNotConfigured()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.MainDb.Updateable<GamePlayerOrderPolicyEntity>()
                .SetColumns(row => row.IsContractEnabled == false)
                .Where(row => row.Id == 910001)
                .ExecuteCommand();
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)GamePlayerOrderErrorCode.NotConfigured, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_CatalogDisabled_ReturnsOfferUnavailable()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.MainDb.Updateable<GamePlayerOrderCatalogEntity>()
                .SetColumns(row => row.Status == GamePlayerOrderCatalogStatus.Disabled)
                .Where(row => row.CatalogVersion == GamePlayerOrderTestContext.CatalogVersion)
                .ExecuteCommand();
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));

            Assert.Equal((int)GamePlayerOrderErrorCode.OfferUnavailable, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task CreateOrder_AreaPolicy_OverridesApplicationDefault()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.MainDb.Insertable(new GamePlayerOrderPolicyEntity
            {
                Id = 910002,
                ApplicationId = db.TestApplication.Id,
                AreaId = GamePlayerOrderTestContext.OtherAreaId,
                IsContractEnabled = true,
                Environment = GamePlayerOrderEnvironment.Sandbox,
                CatalogVersion = GamePlayerOrderTestContext.AreaCatalogVersion,
                AllowedChannels = "wechatminigame",
                OrderPayableSeconds = 1800,
                BattlePassSeason = "season-2026",
                SeasonStartAt = 1_700_000_000,
                SeasonEndAt = 1_900_000_000,
            }).ExecuteCommand();
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var inArea = GamePlayerOrderTestContext.Create(db.TestApplication.Id, playerId: "3002", areaId: "2002");

            var accepted = ClientApiResultReader.Read(await controller.Create(inArea));
            Assert.Equal(0, ClientApiResultReader.Code(accepted));
            Assert.Equal(GamePlayerOrderTestContext.AreaCatalogVersion,
                ClientApiResultReader.Data(accepted).GetProperty("CatalogVersion").GetString());
            Assert.Equal(GamePlayerOrderTestContext.AreaCatalogVersion, Assert.Single(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync()).CatalogVersion);
        }
    }

}
