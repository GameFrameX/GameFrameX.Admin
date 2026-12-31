using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Tests.GamePlayerOrder;
using GameFrameX.Entity.System;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 网页商城端点：商品查询、下单快照与支付回调。回调并入统一发货账本后，这里只验证信任链（验签、查单、归属、金额、状态守卫）、
/// 支付确认（认领 + 交易号）、账本占位与内联投递的结算结果；退避、核对、转人工、区服离线与并发由 <see cref="WebShopFulfillmentTests"/> 覆盖。
/// </summary>
public sealed class ClientApiWebShopEndpointTests
{
    [Fact]
    public async Task GameWebShop_Get_ReturnsOnlyListedGoods()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedWebShop(5001, "6.50", WebShopTestContext.ItemJson(), true, 20);
            db.SeedWebShop(5002, "7.50", WebShopTestContext.ItemJson(), false, 30);
            var controller = CreateController(db);
            var result = await controller.Get(new GameWebShopListRequest { PackageId = CommerceTestContext.PackageId });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Single(data.EnumerateArray());
            Assert.Equal(5001, data[0].GetProperty("Id").GetInt64());
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_BuildsCallbackUrlFromSiteRootWithPackageSegment()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, "https://client.example.test", out var handler, out var controller);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Contains("/submit.php", handler.RequestPaths);
            // 站点根地址自动补全路由段 + 当前分包段，提交给网关的 notify_url 能命中 {packageId} 路由
            Assert.Contains(handler.RequestBodies, requestBody => requestBody.Contains("notify_url=https%3A%2F%2Fclient.example.test%2F" + db.TestApplication.Id + "%2F7001%2FNotifyWebShop", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_RejectsLegacyThreeSegmentCallbackUrl()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, "https://client.example.test/api/GameWebShop/NotifyWebShop/123/456/7001", out var handler, out var controller);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AreaErrorCode.AreaCannotBuy, ClientApiResultReader.Code(root));
            // 旧三段地址不再去段重建：下单前拒绝，不提交网关
            Assert.DoesNotContain("/submit.php", handler.RequestPaths);
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_RejectsUnmappableCallbackUrl()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, "https://client.example.test/pay/notify", out var handler, out var controller);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            // 无法映射到回调路由的地址在下单前拒绝：不提交网关、不预创建订单
            Assert.Equal((int)AreaErrorCode.AreaCannotBuy, ClientApiResultReader.Code(root));
            Assert.DoesNotContain("/submit.php", handler.RequestPaths);
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_DoesNotRequireLegacyScopeContext()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, null, out _, out var controller);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(0, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_PersistsOrderWithSingleKeyCallbackRouteAndGameItemSnapshot()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, null, out var handler, out var controller);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            var order = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
            Assert.Contains(handler.RequestBodies, requestBody => requestBody.Contains("NotifyWebShop", StringComparison.Ordinal));
            // 订单快照写游戏侧道具 id（ConfigId），投递器原样发送；数量等字段与商品配置一致
            var snapshot = JsonHelper.Deserialize<GamePlayerOrderRewardSnapshot>(order.Content)!;
            Assert.Equal(3001, snapshot.PlayerId);
            Assert.DoesNotContain("RoleId", order.Content, StringComparison.OrdinalIgnoreCase);
            var item = Assert.Single(snapshot.RewardsItem);
            Assert.Equal(90011, item.Id);
            Assert.Equal(2, item.Count);
            Assert.Equal("网页支付", order.PayChannel);
        }
    }

    [Fact]
    public async Task GameWebShop_Buy_RejectsGoodsWithoutGameItemConfig_AndCreatesNoOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, null, out var handler, out var controller, 0);

            var result = await controller.Buy(BuyRequest());

            var root = ClientApiResultReader.Read(result);
            // 商品未配置游戏道具时在下单前拒绝：不提交网关、不预创建订单
            Assert.Equal((int)GamePlayerOrderOperationErrorCode.WebShopNotFound, ClientApiResultReader.Code(root));
            Assert.Equal("商品不存在", ClientApiResultReader.Message(root));
            Assert.DoesNotContain("/submit.php", handler.RequestPaths);
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_ClaimsOrderAndSettlesThroughUnifiedLedger()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            // 支付确认：认领为未发货并记录渠道交易号；投递前置门按旧渠道口径补记已确认流水
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal("provider-" + outTradeNo, order.ProviderTransactionId);
            Assert.Equal(ChannelTransactionResult.Confirmed, Assert.Single(await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync()).Result);
            // 同一投递器发货：恰一次 req_player_send_item，不再有邮件直发；累充走唯一口径
            Assert.Equal(1, handler.GameServer.GrantCalls);
            Assert.Equal(0, handler.Count("/game/api/post_mail"));
            Assert.Equal(90011, Assert.Single(Assert.Single(handler.GameServer.SeenItems)).Key);
            Assert.Equal(650, player.AllRecharge);
            // 账本恰一行并已入账
            var ledger = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
            Assert.Equal(GamePlayerOrderFulfillmentTypeEnum.Purchase, ledger.Type);
            Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
            Assert.Equal(FulfillmentKeys.Purchase(db.TestApplication.Id, outTradeNo), ledger.IdempotencyKey);
            Assert.Equal(1, ledger.AttemptCount);
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_SandboxPlayer_ShipsWithoutRecharge()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            db.MainDb.Updateable<GamePlayerEntity>().SetColumns(player => player.IsSandbox == true).Where(player => player.Id == 3001).ExecuteCommand();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db, isSandbox: true)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            // 沙盒订单照常发货但不再累充（并入统一账本后与内购旧渠道一致）
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal(1, handler.GameServer.GrantCalls);
            Assert.Equal(0, player.AllRecharge);
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_IgnoresNonSuccessTrade()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, tradeStatus: "WAIT_BUYER_PAY"));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            // 未支付不发货：没有意图，没有投递，订单保持未付款
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
            Assert.Equal(0, handler.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsForgedSign()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, overrideSign: "forged-sign"));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            // 验签缺省强制：伪造签名一律拒绝且不发货（不再有 log 灰度放行）
            Assert.Equal((int)AuthErrorCode.SignatureVerifyFailed, ClientApiResultReader.Code(root));
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
            Assert.Equal(0, player.AllRecharge);
            Assert.Equal(0, handler.GameServer.GrantCalls);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_ShipsFromOrderSnapshotWhenShopChangedOrDelisted()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, null, out _, out var buyer);
            var handler = CallbackGameServerHandler.Create();
            var bought = ClientApiResultReader.Read(await buyer.Buy(BuyRequest()));
            Assert.Equal(0, ClientApiResultReader.Code(bought));
            var outTradeNo = ClientApiResultReader.Data(bought).GetProperty("OrderId").GetString()!;
            // 下单后商品被修改（换成 goods 12）并下架：发货仍按订单快照（goods 11 的游戏道具 90011）
            db.MainDb.Updateable<GameGoodsEntity>().SetColumns(goods => goods.ConfigId == 90012).Where(goods => goods.Id == 11).ExecuteCommand();
            db.MainDb.Updateable<GameWebShopEntity>()
                .SetColumns(shop => new GameWebShopEntity { ItemJson = JsonHelper.Serialize(new[] { new GameFrameX.Client.Api.GameWebShop.Dto.PropertyItemResponse { Id = 12, ItemId = 12, Count = 9 } }), IsUp = false })
                .Where(shop => shop.Id == 5001).ExecuteCommand();
            var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
            var controller = WebShopTestContext.CreateController(db, handler, TimeProvider.System, intents, WebShopTestContext.CreateDispatcher(db, handler, TimeProvider.System, intents));

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal(650, player.AllRecharge);
            Assert.Equal(1, handler.GameServer.GrantCalls);
            var items = Assert.Single(handler.GameServer.SeenItems);
            Assert.Equal(2, items[90011]);
            Assert.False(items.ContainsKey(90012));
            Assert.Equal(0, handler.Count("/game/api/post_mail"));
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_ReplaySameOutTradeNo_ShipsOnlyOnce()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;
            var request = WebShopTestContext.SignedNotify(outTradeNo);

            var first = ClientApiResultReader.Read(await controller.NotifyWebShop(request));
            var second = ClientApiResultReader.Read(await controller.NotifyWebShop(request));

            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal(0, ClientApiResultReader.Code(first));
            Assert.Equal(0, ClientApiResultReader.Code(second));
            Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
            Assert.Equal(650, player.AllRecharge);
            Assert.Equal(1, handler.GameServer.GrantCalls);
            Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
        }
    }

    [Theory]
    [InlineData(GamePlayerOrderStatusEnum.Voided)]
    [InlineData(GamePlayerOrderStatusEnum.Refunded)]
    public async Task GameWebShop_NotifyWebShop_TerminalStatusOrder_DoesNotShip(GamePlayerOrderStatusEnum status)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);

            // 已作废 / 已退款订单收到有效签名回调：幂等返回成功，不建意图、不发货、不累充、状态不变
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db, status)).OrderId;
            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(status, order.Status);
            Assert.Equal(0, player.AllRecharge);
            Assert.Equal(0, handler.GameServer.GrantCalls);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsAmountMismatch()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, 1.00m));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ClientApiResultReader.Code(root));
            // 金额不符发生在支付确认之前：订单保持未付款，没有意图，没有投递
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
            Assert.Equal(0, player.AllRecharge);
            Assert.Equal(0, handler.GameServer.GrantCalls);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsUnknownOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify("999999999999999999"));

            var root = ClientApiResultReader.Read(result);
            var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ClientApiResultReader.Code(root));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync(u => u.OrderId == "999999999999999999"));
            Assert.Equal(0, player.AllRecharge);
            Assert.Equal(0, handler.GameServer.GrantCalls);
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsPlayerMissingBeforePaymentConfirmation()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            // 订单快照指向不存在的角色：归属校验在认领之前拒绝，不进入支付确认，零发放
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db, playerId: "3999")).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            var root = ClientApiResultReader.Read(result);
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ClientApiResultReader.Code(root));
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
            Assert.Equal(0, handler.GameServer.GrantCalls);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task GameWebShop_NotifyWebShop_ValidatesConfigurationWithoutLegacyAppContext()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var controller = CreateController(db);

            var result = await controller.NotifyWebShop(new GameWebShopBuyNotifyRequest { OutTradeNo = "unknown-order", TradeStatus = "TRADE_SUCCESS" });

            var root = ClientApiResultReader.Read(result);
            Assert.Equal((int)AreaErrorCode.AreaCannotBuy, ClientApiResultReader.Code(root));
            Assert.Equal("当前状态不能购买", ClientApiResultReader.Message(root));
        }
    }

    /// <summary>① 并发：两次 Buy 同时到达各产生恰一张订单（公开单号互不相同、归属一致、摘要与币种齐全），不重复插单。</summary>
    [Fact]
    public async Task GameWebShop_Buy_ConcurrentRequests_CreateExactlyOneOrderEach()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedBuyGraph(db, null, out var handler, out var first);
            var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
            var secondHandler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var second = WebShopTestContext.CreateController(db, secondHandler, TimeProvider.System, intents, WebShopTestContext.CreateDispatcher(db, secondHandler, TimeProvider.System, intents));

            var results = await Task.WhenAll(FulfillmentTestDatabase.SeparateRequestAsync(() => first.Buy(BuyRequest())),
                FulfillmentTestDatabase.SeparateRequestAsync(() => second.Buy(BuyRequest())));

            Assert.All(results, result => Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result))));
            var orders = await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync();
            Assert.Equal(2, orders.Count);
            Assert.Equal(2, orders.Select(order => order.OrderId).Distinct().Count());
            Assert.All(orders, order =>
            {
                Assert.Equal(db.TestApplication.Id, order.ApplicationId);
                Assert.Equal(CommerceTestContext.PackageId, order.SourcePackageId);
                Assert.Equal(CommerceTestContext.PackageId, order.EffectivePackageId);
                Assert.Equal("3001", order.PlayerId);
                Assert.Equal("1001", order.AccountId);
                Assert.Equal(2001, order.AreaId);
                Assert.Equal(WebShopTestContext.Currency, order.Currency);
                Assert.Equal(FulfillmentItems.CanonicalDigest(order.Content), order.GrantDigest);
                Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                Assert.False(order.IsDirectPurchase);
            });
            Assert.Equal(1, handler.Count("/submit.php"));
            Assert.Equal(1, secondHandler.Count("/submit.php"));
        }
    }

    /// <summary>① 金额：回调金额与订单金额不符不写流水，不认领、不建意图、不发货。</summary>
    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsAmountMismatch_WithoutTransaction()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, 1.00m));

            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo)).Status);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync());
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
            Assert.Equal(0, handler.GameServer.GrantCalls);
        }
    }

    /// <summary>① 币种：订单币种与回调事实（zlpay 结算 CNY）不符同样不写流水，不确认。</summary>
    [Fact]
    public async Task GameWebShop_NotifyWebShop_RejectsCurrencyMismatch_WithoutTransaction()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db, currency: "USD")).OrderId;

            var result = await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo));

            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo)).Status);
            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync());
            Assert.Equal(0, handler.GameServer.GrantCalls);
        }
    }

    /// <summary>① 串单：已付订单再来一笔不同交易号的回调只隔离为 Conflict，不重复确认、不发货、不应答成功；同一交易的重复通知幂等。</summary>
    [Fact]
    public async Task GameWebShop_NotifyWebShop_IsolatesConflictingTransaction_ForPaidOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedShop();
            var handler = CallbackGameServerHandler.Create();
            var controller = CreateController(db, handler);
            var outTradeNo = (await WebShopTestContext.SeedUnpaidOrderAsync(db)).OrderId;
            // 首个交易确认支付；内联投递被明确拒绝（退避中），订单停在已付款未发货，便于观察第二笔交易的处理。
            handler.GameServer.NextBusinessCode = 1001;
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, tradeNo: "txn-a")))));
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, tradeNo: "txn-a")))));
            Assert.Equal(1, handler.GameServer.GrantCalls);

            var conflict = ClientApiResultReader.Read(await controller.NotifyWebShop(WebShopTestContext.SignedNotify(outTradeNo, tradeNo: "txn-b")));

            Assert.Equal((int)GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ClientApiResultReader.Code(conflict));
            var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.OrderId == outTradeNo);
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, order.Status);
            Assert.Equal("txn-a", order.ProviderTransactionId);
            var transactions = await db.MainDb.Queryable<GamePlayerOrderChannelTransactionEntity>().ToListAsync();
            // 同一交易的重复通知按已登记流水幂等返回，不另记行；冲突交易隔离为 conflict 行。
            Assert.Equal(new[] { ChannelTransactionResult.Confirmed, ChannelTransactionResult.Conflict }, transactions.Select(row => row.Result).OrderBy(result => result, StringComparer.Ordinal).ToArray());
            Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
            Assert.Equal(1, handler.GameServer.GrantCalls);
            Assert.Equal(0, handler.GameServer.GrantsDelivered);
        }
    }

    /// <summary>① 归属：统一建单核心在事务内复核分包与角色归属，跨应用分包 / 跨账号 / 跨区服的订单行不会落库；归属一致的订单补齐角色注册时间。</summary>
    [Fact]
    public async Task GamePlayerOrderCreationService_CreateOrder_RejectsForeignPackageAndPlayer()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
            db.SeedPlayer(3001, 1001, 2001);
            db.SeedPackage(CommerceTestContext.PackageId, "webshop.own");
            db.SeedApplication(8_000_000_002, "webshop-other");
            db.SeedPackage(6002, "webshop.other", 8_000_000_002);
            db.InitBusinessTables(typeof(GamePlayerOrderEntity));
            var service = new GamePlayerOrderCreationService(db.MainDb, TimeProvider.System);
            db.SeedGoods(11, configId: 90011);
            var rewards = new[] { new GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse { Id = 11, Count = 2 } };
            var content = WebShopTestContext.SnapshotJson();

            GamePlayerOrderEntity Draft(long packageId, string accountId, long areaId)
            {
                return new GamePlayerOrderEntity
                {
                    ApplicationId = db.TestApplication.Id, SourcePackageId = packageId, EffectivePackageId = packageId, AreaId = areaId, OrderId = "shop-own",
                    PlayerId = "3001", AccountId = accountId, Amount = 650, Content = content, GrantDigest = FulfillmentItems.CanonicalDigest(content),
                    Currency = WebShopTestContext.Currency, PayChannel = "网页支付", Channel = "聚支付平台", Platform = "web", Status = GamePlayerOrderStatusEnum.Unpaid, AdventureSuffix = string.Empty
                };
            }

            var packageError = await Assert.ThrowsAsync<GamePlayerOrderException>(() => service.CreateOrderAsync(Draft(6002, "1001", 2001), rewards));
            Assert.Equal(PaymentErrorCode.PackageIdentityRequired, packageError.PaymentCode);
            var accountError = await Assert.ThrowsAsync<GamePlayerOrderException>(() => service.CreateOrderAsync(Draft(CommerceTestContext.PackageId, "9999", 2001), rewards));
            Assert.Equal(GamePlayerOrderErrorCode.ScopeMismatch, accountError.Code);
            var areaError = await Assert.ThrowsAsync<GamePlayerOrderException>(() => service.CreateOrderAsync(Draft(CommerceTestContext.PackageId, "1001", 9999), rewards));
            Assert.Equal(GamePlayerOrderErrorCode.ScopeMismatch, areaError.Code);
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());

            var created = await service.CreateOrderAsync(Draft(CommerceTestContext.PackageId, "1001", 2001), rewards);
            Assert.True(created.Id > 0);
            Assert.NotEqual(0, created.PlayerRegisterTime);
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    /// <summary>Buy 用图：区服 / 角色 / 商品（ConfigId 可指定）/ 商城商品 / 分包支付配置；控制器沿用通用假应答。</summary>
    private static void SeedBuyGraph(ClientApiTestDb db, string? notifyUrl, out ClientApiRecordingHttpHandler handler, out GameWebShopController controller, int configId = 90011)
    {
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedPlayer(3001, 1001, 2001);
        db.SeedWebShop(5001, "6.50", WebShopTestContext.ItemJson());
        db.SeedGoods(11, configId: configId);
        db.SeedSystemConfig("web_shop_params:" + CommerceTestContext.PackageId, WebShopTestContext.ConfigJson(notifyUrl ?? "https://client.example.test"));

        db.InitBusinessTables(typeof(GameWebShopEntity), typeof(GamePlayerEntity), typeof(GameAreaEntity), typeof(GamePlayerOrderEntity), typeof(GameGoodsEntity), typeof(SystemConfigEntity));
        handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        controller = WebShopTestContext.CreateController(db, handler, TimeProvider.System, intents, WebShopTestContext.CreateDispatcher(db, handler, TimeProvider.System, intents));
    }

    /// <summary>回调用控制器：只挂上下文与投递器，不植入商城图（由各用例按需 SeedShop）。</summary>
    private static GameWebShopController CreateController(ClientApiTestDb db, CallbackGameServerHandler? handler = null)
    {
        handler ??= CallbackGameServerHandler.Create();
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        return WebShopTestContext.CreateController(db, handler, TimeProvider.System, intents, WebShopTestContext.CreateDispatcher(db, handler, TimeProvider.System, intents));
    }

    private static GameWebShopBuyRequest BuyRequest()
    {
        return new GameWebShopBuyRequest { PackageId = CommerceTestContext.PackageId, Id = 5001, AreaId = 2001, PlayerId = 3001, Type = "alipay" };
    }
}