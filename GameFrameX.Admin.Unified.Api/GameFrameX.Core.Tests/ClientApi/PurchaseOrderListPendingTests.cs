using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连在途订单分页契约：服务端快照成员、稳定页序、游标防篡改/过期/跨域，终局单排除。
/// 页序约定：按不可变创建时间与唯一内部键倒序，最新下单在前；本夹具顺序下单，故期望为创建顺序的逆序。
/// </summary>
public sealed class PurchaseOrderListPendingTests
{
    [Fact]
    public async Task ListPending_FiveOrders_LimitTwo_ReturnsTwoTwoOne_ThenNoCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            var created = await CreateCurrencyOrdersAsync(controller, 5);

            var first = await PageAsync(controller, List(limit: 2));
            var second = await PageAsync(controller, List(limit: 2, cursor: first.Cursor));
            var third = await PageAsync(controller, List(limit: 2, cursor: second.Cursor));

            Assert.Equal(2, first.Ids.Count);
            Assert.Equal(2, second.Ids.Count);
            Assert.Single(third.Ids);
            Assert.NotNull(first.Cursor);
            Assert.NotNull(second.Cursor);
            Assert.Null(third.Cursor);
            var all = first.Ids.Concat(second.Ids).Concat(third.Ids).ToList();
            Assert.Equal(Enumerable.Reverse(created).ToList(), all);
            Assert.Equal(5, all.Distinct().Count());
            Assert.True(first.AsOf > 0);
            Assert.Equal(JsonValueKind.Null, third.Root.GetProperty("NextCursor").ValueKind);
            Assert.Equal(JsonValueKind.Null, third.Root.GetProperty(nameof(PurchaseOrderPageResponse.Items))[0].GetProperty(nameof(PurchaseOrderSnapshotResponse.PayPayload)).ValueKind);
            Assert.False(third.Root.GetProperty(nameof(PurchaseOrderPageResponse.Items))[0].TryGetProperty("ClientRequestId", out _));
        }
    }

    [Fact]
    public async Task ListPending_NoInFlightOrders_ReturnsEmptyItems_AndNullCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());

            var page = await PageAsync(controller, List());

            Assert.Empty(page.Ids);
            Assert.Null(page.Cursor);
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderPageSnapshotEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task ListPending_ExcludesTerminalOrders_KeepsRecoverableOnes()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            var orders = await CreateCurrencyOrdersAsync(controller, 5);
            await SetStatesAsync(db, orders[0], PurchaseOrderPaymentState.ClosedUnpaid, PurchaseOrderDeliveryState.None);
            await SetStatesAsync(db, orders[1], PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.Settled);
            await SetStatesAsync(db, orders[2], PurchaseOrderPaymentState.LatePaid, PurchaseOrderDeliveryState.AwaitingReceipt);
            await SetStatesAsync(db, orders[3], PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.Settled, PurchaseOrderRefundState.Requested);
            // orders[4] 保持待支付。

            var page = await PageAsync(controller, List(limit: 10));

            Assert.Equal(new[] { orders[4], orders[3], orders[2] }, page.Ids);
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderPageSnapshotEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task ListPending_SnapshotStable_WhenOrdersChangeBetweenPages_NewSnapshotReflectsChanges()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            var created = await CreateCurrencyOrdersAsync(controller, 4);
            var first = await PageAsync(controller, List(limit: 2));
            Assert.Equal(new[] { created[3], created[2] }, first.Ids);

            // 翻页期间：新增一笔、首页首单变为已付、次页首单被关闭、次页次单变为已付。
            var added = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, clientRequestId: OtherKeyId(90))));
            await SetStatesAsync(db, created[3], PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.Pending);
            await SetStatesAsync(db, created[1], PurchaseOrderPaymentState.ClosedUnpaid, PurchaseOrderDeliveryState.None);
            await SetStatesAsync(db, created[0], PurchaseOrderPaymentState.Paid, PurchaseOrderDeliveryState.Pending);

            // 旧快照成员不变：次页仍是原来的两单（已关闭的成员仍在清单内），不因新增而串页，状态取当前最新事实。
            var second = await PageAsync(controller, List(limit: 2, cursor: first.Cursor));
            Assert.Equal(new[] { created[1], created[0] }, second.Ids);
            Assert.Equal("closedUnpaid", second.Root.GetProperty(nameof(PurchaseOrderPageResponse.Items))[0].GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
            Assert.Equal("paid", second.Root.GetProperty(nameof(PurchaseOrderPageResponse.Items))[1].GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
            // 同一游标重放得到同一页成员。
            var secondAgain = await PageAsync(controller, List(limit: 2, cursor: first.Cursor));
            Assert.Equal(second.Ids, secondAgain.Ids);
            // 新一轮首页反映新增、终局排除与最新状态。
            var fresh = await PageAsync(controller, List(limit: 10));
            Assert.Equal(new[] { added, created[3], created[2], created[0] }, fresh.Ids);
            Assert.Equal("paid", fresh.Root.GetProperty(nameof(PurchaseOrderPageResponse.Items))[1].GetProperty(nameof(PurchaseOrderSnapshotResponse.PaymentState)).GetString());
        }
    }

    [Fact]
    public async Task ListPending_TamperedCursor_ReturnsInvalidCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(controller, 3);
            var first = await PageAsync(controller, List(limit: 1));
            var tampered = (first.Cursor![0] == 'A' ? 'B' : 'A') + first.Cursor[1..];

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: tampered)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_ExpiredCursor_ReturnsInvalidCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = PurchaseOrderTestContext.CreateController(db, clock: clock);
            await CreateCurrencyOrdersAsync(controller, 3);
            var first = await PageAsync(controller, List(limit: 1));

            clock.AdvanceSeconds(15 * 60 + 1);
            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: first.Cursor)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_CursorFromAnotherAccount_ReturnsInvalidCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(controller, 3);
            var first = await PageAsync(controller, List(limit: 1));
            var foreignController = PurchaseOrderTestContext.CreateController(db, userId: PurchaseOrderTestContext.ForeignUserId);

            var root = ClientApiResultReader.Read(await foreignController.ListPendingOrders(List(limit: 1, cursor: first.Cursor, playerId: "3003")));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_CursorFromAnotherArea_ReturnsInvalidCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(controller, 3);
            var first = await PageAsync(controller, List(limit: 1));

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: first.Cursor, playerId: "3002", areaId: "2002")));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_CursorOffsetBeyondSnapshot_ReturnsInvalidCursor()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(controller, 2);
            await PageAsync(controller, List(limit: 1));
            var snapshot = await db.MainDb.Queryable<GamePurchaseOrderPageSnapshotEntity>().SingleAsync();
            var beyond = new PurchaseOrderCursorCodec(ContractOptions()).Encode(snapshot.Id, 99);

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: beyond)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task ListPending_LimitOutOfBounds_ReturnsInvalidRequest(int limit)
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: limit)));

            Assert.Equal((int)PurchaseOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_DefaultLimitTwenty_AndMaxHundred_Accepted()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(controller, 3);

            var byDefault = await PageAsync(controller, List());
            var byMax = await PageAsync(controller, List(limit: 100));

            Assert.Equal(3, byDefault.Ids.Count);
            Assert.Equal(3, byMax.Ids.Count);
            Assert.Null(byDefault.Cursor);
        }
    }

    [Fact]
    public async Task ListPending_ScopesToOwnRoleAreaAcrossEnvironments()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());
            var own = await CreateCurrencyOrdersAsync(controller, 2);
            await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, playerId: "3002", areaId: "2002", clientRequestId: OtherKeyId(91)));
            var foreignController = PurchaseOrderTestContext.CreateController(db, userId: PurchaseOrderTestContext.ForeignUserId);
            await foreignController.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, playerId: "3003", clientRequestId: OtherKeyId(92)));
            var otherEnvironment = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.PublicOrderId == own[0]);
            otherEnvironment.Environment = PurchaseOrderEnvironment.Release;
            await db.MainDb.Updateable(otherEnvironment).ExecuteCommandAsync();

            var page = await PageAsync(controller, List(limit: 10));

            Assert.Equal(new[] { own[1], own[0] }, page.Ids);
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 10))));
            Assert.Equal(new[] { "sandbox", "release" }, data.GetProperty(nameof(PurchaseOrderPageResponse.Items)).EnumerateArray().Select(x => x.GetProperty(nameof(PurchaseOrderSnapshotResponse.Env)).GetString()));
        }
    }

    [Fact]
    public async Task ListPending_ForeignRoleScope_ReturnsScopeMismatch()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var controller = PurchaseOrderTestContext.CreateController(db, options: ContractOptions());

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(playerId: "3003")));

            Assert.Equal((int)PurchaseOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_ExpiredSnapshot_IsRemovedOnAccess()
    {
        using (var db = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = PurchaseOrderTestContext.CreateController(db, clock: clock);
            await CreateCurrencyOrdersAsync(controller, 3);
            var first = await PageAsync(controller, List(limit: 1));
            Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderPageSnapshotEntity>().CountAsync());

            clock.AdvanceSeconds(16 * 60);
            await controller.ListPendingOrders(List(limit: 1, cursor: first.Cursor));

            // 过期快照在访问时清理，不保留可被重放的旧成员清单。
            Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOrderPageSnapshotEntity>().CountAsync());
        }
    }

    private static PurchaseOrderContractOptions ContractOptions()
    {
        return new PurchaseOrderContractOptions { CursorSigningKeys = { PurchaseOrderTestContext.CursorKey } };
    }

    private static ListPendingPurchaseOrdersRequest List(int? limit = null, string? cursor = null, string playerId = "3001", string areaId = "2001")
    {
        return new ListPendingPurchaseOrdersRequest
        {
            ProtocolVersion = PurchaseOrderProtocolVersion.Current,
            PlayerId = playerId,
            AreaId = areaId,
            Limit = limit,
            Cursor = cursor,
            PackageId = CommerceTestContext.PackageId,
        };
    }

    private static async Task<PageView> PageAsync(GamePurchaseOrderController controller, ListPendingPurchaseOrdersRequest request)
    {
        var root = ClientApiResultReader.Read(await controller.ListPendingOrders(request));
        Assert.Equal(0, ClientApiResultReader.Code(root));
        var data = ClientApiResultReader.Data(root);
        var ids = data.GetProperty(nameof(PurchaseOrderPageResponse.Items)).EnumerateArray().Select(item => item.GetProperty(nameof(PurchaseOrderSnapshotResponse.OrderId)).GetString()!).ToList();
        var next = data.GetProperty("NextCursor");
        return new PageView(data, data.GetProperty("AsOf").GetInt64(), ids, next.ValueKind == JsonValueKind.Null ? null : next.GetString());
    }

    private static async Task<List<string>> CreateCurrencyOrdersAsync(GamePurchaseOrderController controller, int count)
    {
        var ids = new List<string>();
        for (var index = 1; index <= count; index++)
        {
            ids.Add(PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(
                PurchaseOrderTestContext.Create(productId: "100001", offerKey: "offer_Currency", seasonId: null, clientRequestId: OtherKeyId(100 + index)))));
        }

        return ids;
    }

    private static async Task SetStatesAsync(ClientApiTestDb db, string publicOrderId, string paymentState, string deliveryState, string refundState = PurchaseOrderRefundState.None)
    {
        var order = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(row => row.PublicOrderId == publicOrderId);
        order.PaymentState = paymentState;
        order.DeliveryState = deliveryState;
        order.RefundState = refundState;
        await db.MainDb.Updateable(order).ExecuteCommandAsync();
    }

    private static string OtherKeyId(int index)
    {
        return "00000000-0000-4000-8000-" + index.ToString("D12");
    }

    private sealed record PageView(JsonElement Root, long AsOf, List<string> Ids, string? Cursor);
}
