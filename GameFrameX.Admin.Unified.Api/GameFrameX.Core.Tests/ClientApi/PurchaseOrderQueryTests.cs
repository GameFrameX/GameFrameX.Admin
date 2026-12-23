using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连精确查单契约：只读、三态独立返回、不回放支付载荷，不可见与不存在对外等价。
/// </summary>
public sealed class PurchaseOrderQueryTests
{
    [Fact]
    public async Task QueryOrder_ReturnsThreeStateSnapshot_WithoutPayPayload()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            await SetStatesAsync(db, PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.AwaitingReceipt);

            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId)));
            var data = ClientApiResultReader.Data(root);

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(orderId, data.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.Equal("paid", data.GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
            Assert.Equal("awaitingReceipt", data.GetProperty("DeliveryState").GetString());
            Assert.Equal("none", data.GetProperty("RefundState").GetString());
            Assert.Equal(12800, data.GetProperty("AmountMinor").GetInt64());
            Assert.Equal(JsonValueKind.Null, data.GetProperty(nameof(PurchaseOrderSnapshotResponse.PayPayload)).ValueKind);
            Assert.Equal(JsonValueKind.Null, data.GetProperty("PayPayloadExpiresAt").ValueKind);
            Assert.False(data.TryGetProperty("ClientRequestId", out _));
            Assert.False(data.TryGetProperty("ReceiptId", out _));
        }
    }

    [Fact]
    public async Task QueryOrder_IsReadOnly()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = PurchaseOrderTestContext.CreateController(db, clock: clock);
            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            var before = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
            var gameOrderBefore = await db.MainDb.Queryable<GameOrderEntity>().SingleAsync();
            clock.AdvanceSeconds(600);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId))));
            await controller.QueryOrder(Query(orderId));

            var after = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
            Assert.Equal(before.UpdateTime, after.UpdateTime);
            Assert.Equal(before.PaymentState, after.PaymentState);
            Assert.Equal(before.ExpiresAt, after.ExpiresAt);
            Assert.Equal(data.GetProperty("UpdatedAt").GetInt64(), before.UpdateTime);
            Assert.Equal(gameOrderBefore.UpdateTime, (await db.MainDb.Queryable<GameOrderEntity>().SingleAsync()).UpdateTime);
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task QueryOrder_SameSkuTwoOrders_ReturnsExactOrderOnly()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var currency = PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null);
            var first = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(currency));
            var second = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, clientRequestId: OtherKeyId(11))));

            var queried = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(second))));

            Assert.Equal(second, queried.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
            Assert.NotEqual(first, queried.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString());
        }
    }

    [Fact]
    public async Task QueryOrder_WrongRole_UnknownOrder_AndForeignAccount_ReturnIdenticalInvisibleResponse()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            var foreignController = PurchaseOrderTestContext.CreateController(db, userId: PurchaseOrderTestContext.ForeignUserId);

            var missing = ClientApiResultReader.Read(await controller.QueryOrder(Query("PO261217MISSINGMISSINGMISSING00")));
            var wrongRole = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId, playerId: "3003")));
            var wrongArea = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId, areaId: "2002")));
            var foreignAccount = ClientApiResultReader.Read(await foreignController.QueryOrder(Query(orderId)));

            Assert.Equal((int)PurchaseOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(missing));
            foreach (var response in new[] { wrongRole, wrongArea, foreignAccount })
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
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>()
                .SetColumns(row => row.Environment == PurchaseOrderEnvironment.Release)
                .Where(row => row.Id == 910001)
                .ExecuteCommand();

            db.MainDb.Updateable<GameRoleEntity>().SetColumns(x => x.IsSandbox == false)
                .Where(x => x.Id == PurchaseOrderTestContext.PlayerId).ExecuteCommand();
            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId)));

            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal("sandbox", ClientApiResultReader.Data(root).GetProperty(nameof(PurchaseOrderSnapshotResponse.Env)).GetString());
            Assert.Equal("sandbox", db.MainDb.Queryable<GamePurchaseOrderEntity>().Single().Environment);
        }
    }

    [Fact]
    public async Task PaymentDecision_SecondPackageCannotReadOriginalListOrDetail()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var id = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            db.MainDb.Updateable<GameRoleEntity>().SetColumns(x => x.IsSandbox == false)
                .Where(x => x.Id == PurchaseOrderTestContext.PlayerId).ExecuteCommand();
            db.SeedPackage(8003, "purchase.other");
            GameApi.PlayerBusinessTestContext.Attach(controller, db, PurchaseOrderTestContext.UserId, packageId: 8003);
            var query = Query(id);
            query.PackageId = 8003;
            var detail = ClientApiResultReader.Read(await controller.QueryOrder(query));
            Assert.Equal((int)PurchaseOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(detail));
            var list = await controller.ListPendingOrders(new ListPendingPurchaseOrdersRequest
            {
                ProtocolVersion = query.ProtocolVersion, PlayerId = query.PlayerId, AreaId = query.AreaId, PackageId = query.PackageId,
            });
            var page = ClientApiResultReader.Read(list);
            Assert.Equal(0, ClientApiResultReader.Code(page));
            Assert.Empty(ClientApiResultReader.Data(page).GetProperty(nameof(PurchaseOrderPageResponse.Items)).EnumerateArray());
            Assert.Equal("sandbox", db.MainDb.Queryable<GamePurchaseOrderEntity>().Single().Environment);
        }
    }

    [Fact]
    public async Task QueryOrder_ReceiptFields_AppearOnlyWhenBoundToPersistentReceipt()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var orderId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(PurchaseOrderTestContext.Create()));
            await SetStatesAsync(db, PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.Settled, receiptId: "rcpt-0001", revision: "42");

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(Query(orderId))));

            Assert.Equal("rcpt-0001", data.GetProperty("ReceiptId").GetString());
            Assert.Equal("42", data.GetProperty("EntitlementRevision").GetString());
            Assert.Equal("settled", data.GetProperty("DeliveryState").GetString());
        }
    }

    [Fact]
    public async Task QueryOrder_MalformedOrderId_ReturnsOrderNotFound()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);

            var root = ClientApiResultReader.Read(await controller.QueryOrder(Query("", playerId: "3001")));

            Assert.Equal((int)PurchaseOrderErrorCode.OrderNotFound, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task QueryOrder_ProtocolVersionMismatch_ReturnsProtocolMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db);
            var request = Query("PO261217MISSINGMISSINGMISSING00");
            request.ProtocolVersion = "0";

            var root = ClientApiResultReader.Read(await controller.QueryOrder(request));

            Assert.Equal((int)PurchaseOrderErrorCode.ProtocolMismatch, ClientApiResultReader.Code(root));
        }
    }

    private static QueryPurchaseOrderRequest Query(string orderId, string playerId = "3001", string areaId = "2001")
    {
        return new QueryPurchaseOrderRequest
        {
            ProtocolVersion = PurchaseOrderProtocolVersion.Current,
            PlayerId = playerId,
            AreaId = areaId,
            OrderId = orderId,
            PackageId = CommerceTestContext.PackageId,
        };
    }

    private static async Task SetStatesAsync(ClientApiTestDb db, string paymentState, string deliveryState,
        string refundState = PurchaseOrderRefundState.None, string? receiptId = null, string? revision = null)
    {
        var order = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync();
        order.PaymentState = paymentState;
        order.DeliveryState = deliveryState;
        order.RefundState = refundState;
        order.ReceiptId = receiptId;
        order.EntitlementRevision = revision;
        await db.MainDb.Updateable(order).ExecuteCommandAsync();
    }

    private static string OtherKeyId(int index)
    {
        return "00000000-0000-4000-8000-" + index.ToString("D12");
    }
}
