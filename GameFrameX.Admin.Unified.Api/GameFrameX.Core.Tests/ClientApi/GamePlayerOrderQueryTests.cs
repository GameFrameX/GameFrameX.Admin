using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连精确查单契约：只读、返回单一订单状态、不回放支付载荷，不可见与不存在对外等价。
/// </summary>
public sealed class GamePlayerOrderQueryTests
{
    [Fact]
    public async Task QueryOrder_ReturnsStatusSnapshot_WithoutPayPayload()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            await SetStatusAsync(db, GamePlayerOrderStatusEnum.NotShipped);

            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId)));
            var data = ClientApiResultReader.Data(root);

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(orderId, data.GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString());
            Assert.Equal((int)GamePlayerOrderStatusEnum.NotShipped, data.GetProperty(nameof(GamePlayerOrderQueryResponse.Status)).GetInt32());
            Assert.Equal(12800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal(JsonValueKind.Null, data.GetProperty(nameof(GamePlayerOrderQueryResponse.PayPayload)).ValueKind);
            Assert.Equal(JsonValueKind.Null, data.GetProperty("PayPayloadExpiresAt").ValueKind);

            Assert.False(data.TryGetProperty("ReceiptId", out _));
        }
    }

    [Fact]
    public async Task QueryOrder_IsReadOnly()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = GamePlayerOrderTestContext.CreateController(db, clock: clock);
            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            var before = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            var gamePlayerOrderBefore = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            clock.AdvanceSeconds(600);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId))));
            await controller.QueryOrder(Query(orderId));

            var after = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
            Assert.Equal(before.UpdateTime, after.UpdateTime);
            Assert.Equal(before.Status, after.Status);
            Assert.Equal(before.ExpiresAt, after.ExpiresAt);
            Assert.Equal(data.GetProperty("UpdatedAt").GetInt64(), before.UpdateTime);
            Assert.Equal(gamePlayerOrderBefore.UpdateTime, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync()).UpdateTime);
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task QueryOrder_SameProductTwoOrders_ReturnsExactOrderOnly()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var currency = GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001");
            var first = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(currency));
            var second = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));

            var queried = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(second))));

            Assert.Equal(second, queried.GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString());
            Assert.NotEqual(first, queried.GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString());
        }
    }

    [Fact]
    public async Task QueryOrder_WrongPlayer_UnknownOrder_AndForeignAccount_ReturnIdenticalInvisibleResponse()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            var foreignController = GamePlayerOrderTestContext.CreateController(db, userId: GamePlayerOrderTestContext.ForeignUserId);

            var missing = ClientApiResultReader.Read(await controller.QueryOrder(Query("PO261217MISSINGMISSINGMISSING00")));
            var wrongPlayer = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId, playerId: "3003")));
            var wrongArea = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId, areaId: "2002")));
            var foreignAccount = ClientApiResultReader.Read(await foreignController.QueryOrder(Query(orderId)));

            Assert.Equal((int)GamePlayerOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(missing));
            foreach (var response in new[] { wrongPlayer, wrongArea, foreignAccount })
            {
                Assert.Equal(ClientApiResultReader.Code(missing), ClientApiResultReader.Code(response));
                Assert.Equal(ClientApiResultReader.Message(missing), ClientApiResultReader.Message(response));
                Assert.Equal(JsonValueKind.Null, ClientApiResultReader.Data(response).ValueKind);
            }
        }
    }

    [Fact]
    public async Task QueryOrder_PolicyEnvironmentChange_PreservesOrder()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            db.MainDb.Updateable<GamePlayerOrderPolicyEntity>()
                .SetColumns(row => row.Environment == GamePlayerOrderEnvironment.Release)
                .Where(row => row.Id == 910001)
                .ExecuteCommand();

            db.MainDb.Updateable<GamePlayerEntity>().SetColumns(x => x.IsSandbox == false)
                .Where(x => x.Id == GamePlayerOrderTestContext.PlayerId).ExecuteCommand();
            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal("sandbox", ClientApiResultReader.Data(root).GetProperty(nameof(GamePlayerOrderQueryResponse.Env)).GetString());
            Assert.Equal("sandbox", db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Environment);
        }
    }

    [Fact]
    public async Task PaymentDecision_SecondPackageCannotReadOriginalListOrDetail()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var id = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            db.MainDb.Updateable<GamePlayerEntity>().SetColumns(x => x.IsSandbox == false)
                .Where(x => x.Id == GamePlayerOrderTestContext.PlayerId).ExecuteCommand();
            db.SeedPackage(8003, "purchase.other");
            GameApi.PlayerBusinessTestContext.Attach(controller, db, GamePlayerOrderTestContext.UserId, packageId: 8003);
            var query = Query(id);
            query.PackageId = 8003;
            var detail = ClientApiResultReader.Read(await controller.QueryOrder(query));
            Assert.Equal((int)GamePlayerOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(detail));
            var list = await controller.ListPendingOrders(new GamePlayerOrderListPendingRequest
            {
                PlayerId = query.PlayerId, AreaId = query.AreaId, PackageId = query.PackageId,
            });
            var page = ClientApiResultReader.Read(list);
            Assert.Equal(0, ClientApiResultReader.Code(page));
            Assert.Empty(ClientApiResultReader.Data(page).GetProperty(nameof(GamePlayerOrderListPendingResponse.Items)).EnumerateArray());
            Assert.Equal("sandbox", db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Environment);
        }
    }

    [Fact]
    public async Task QueryOrder_ShippedOrder_ExposesStatusOnly_NoReceiptColumns()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var orderId = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            await SetStatusAsync(db, GamePlayerOrderStatusEnum.Shipped);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId))));

            // 回执只存在统一账本行上，订单快照不再暴露回执编号或权益版本。
            Assert.Equal((int)GamePlayerOrderStatusEnum.Shipped, data.GetProperty(nameof(GamePlayerOrderQueryResponse.Status)).GetInt32());
            Assert.False(data.TryGetProperty("ReceiptId", out _));
            Assert.False(data.TryGetProperty("EntitlementRevision", out _));
        }
    }

    [Fact]
    public async Task QueryOrder_MalformedOrderId_ReturnsOrderNotFound()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query("", playerId: "3001")));

            Assert.Equal((int)GamePlayerOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(root));
        }
    }

    private static GamePlayerOrderQueryRequest Query(string orderId, string playerId = "3001", string areaId = "2001")
    {
        return new GamePlayerOrderQueryRequest
        {
            PlayerId = playerId,
            AreaId = areaId,
            OrderId = orderId,
            PackageId = CommerceTestContext.PackageId,
        };
    }

    private static async Task SetStatusAsync(ClientApiTestDb db, GamePlayerOrderStatusEnum status)
    {
        var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync();
        order.Status = status;
        await db.MainDb.Updateable(order).ExecuteCommandAsync();
    }

}
