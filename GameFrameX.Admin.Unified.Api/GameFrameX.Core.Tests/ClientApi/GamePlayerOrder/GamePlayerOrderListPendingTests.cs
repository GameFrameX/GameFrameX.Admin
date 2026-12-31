using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连在途订单分页契约：按 (创建时间, 内部键) 的键集分页、稳定页序，游标防篡改/过期，终局单排除。
/// 页序约定：按不可变创建时间与唯一内部键倒序，最新下单在前；本夹具顺序下单，故期望为创建顺序的逆序。
/// </summary>
public sealed class GamePlayerOrderListPendingTests
{
    [Fact]
    public async Task ListPending_FiveOrders_LimitTwo_ReturnsTwoTwoOne_ThenNoCursor()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            var created = await CreateCurrencyOrdersAsync(db, controller, 5);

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
            Assert.Equal(JsonValueKind.Null, third.Root.GetProperty(nameof(GamePlayerOrderListPendingResponse.Items))[0].GetProperty(nameof(GamePlayerOrderQueryResponse.PayPayload)).ValueKind);

        }
    }

    [Fact]
    public async Task ListPending_NoInFlightOrders_ReturnsEmptyItems_AndNullCursor()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());

            var page = await PageAsync(controller, List());

            Assert.Empty(page.Ids);
            Assert.Null(page.Cursor);
        }
    }

    [Fact]
    public async Task ListPending_ExcludesTerminalOrders_KeepsRecoverableOnes()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            var orders = await CreateCurrencyOrdersAsync(db, controller, 6);
            await SetStatusAsync(db, orders[0], GamePlayerOrderStatusEnum.Voided);
            await SetStatusAsync(db, orders[1], GamePlayerOrderStatusEnum.Shipped);
            // 关单后到账的订单照常按已付待发处理，仍属在途。
            await SetStatusAsync(db, orders[2], GamePlayerOrderStatusEnum.NotShipped);
            await SetStatusAsync(db, orders[3], GamePlayerOrderStatusEnum.InitiateRefund);
            await SetStatusAsync(db, orders[5], GamePlayerOrderStatusEnum.Refunded);
            // orders[4] 保持待支付。

            var page = await PageAsync(controller, List(limit: 10));

            Assert.Equal(new[] { orders[4], orders[3], orders[2] }, page.Ids);
        }
    }

    [Fact]
    public async Task ListPending_KeysetPages_StableWhenOrdersChangeBetweenPages()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            var created = await CreateCurrencyOrdersAsync(db, controller, 4);
            var first = await PageAsync(controller, List(limit: 2));
            Assert.Equal(new[] { created[3], created[2] }, first.Ids);

            // 翻页期间：新增一笔更新的订单、首页首单变为已付（仍在途）、次页首单被关闭（离开在途）、次页次单变为已付。
            var added = GamePlayerOrderTestContext.OrderIdOf(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001")));
            await SetStatusAsync(db, created[3], GamePlayerOrderStatusEnum.NotShipped);
            await SetStatusAsync(db, created[1], GamePlayerOrderStatusEnum.Voided);
            await SetStatusAsync(db, created[0], GamePlayerOrderStatusEnum.NotShipped);

            // 键集分页按 (创建时间, 内部键) 继续：新增订单排在游标之前，只出现在下一轮首页；离开在途的订单不占位，次页只剩仍在途的成员，状态取当前事实。
            var second = await PageAsync(controller, List(limit: 2, cursor: first.Cursor));
            Assert.Equal(new[] { created[0] }, second.Ids);
            Assert.Null(second.Cursor);
            Assert.Equal((int)GamePlayerOrderStatusEnum.NotShipped, second.Root.GetProperty(nameof(GamePlayerOrderListPendingResponse.Items))[0].GetProperty(nameof(GamePlayerOrderQueryResponse.Status)).GetInt32());
            Assert.DoesNotContain(added, first.Ids.Concat(second.Ids));
            // 同一游标重放得到同一页成员。
            var secondAgain = await PageAsync(controller, List(limit: 2, cursor: first.Cursor));
            Assert.Equal(second.Ids, secondAgain.Ids);
            // 新一轮首页反映新增、终局排除与最新状态。
            var fresh = await PageAsync(controller, List(limit: 10));
            Assert.Equal(new[] { added, created[3], created[2], created[0] }, fresh.Ids);
            Assert.Equal((int)GamePlayerOrderStatusEnum.NotShipped, fresh.Root.GetProperty(nameof(GamePlayerOrderListPendingResponse.Items))[1].GetProperty(nameof(GamePlayerOrderQueryResponse.Status)).GetInt32());
        }
    }

    [Fact]
    public async Task ListPending_TamperedCursor_ReturnsInvalidCursor()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(db, controller, 3);
            var first = await PageAsync(controller, List(limit: 1));
            var tampered = (first.Cursor![0] == 'A' ? 'B' : 'A') + first.Cursor[1..];

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: tampered)));

            Assert.Equal((int)GamePlayerOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_ExpiredCursor_ReturnsInvalidCursor()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var clock = new MutableTimeProvider(1_800_000_000);
            var controller = GamePlayerOrderTestContext.CreateController(db, clock: clock);
            await CreateCurrencyOrdersAsync(db, controller, 3);
            var first = await PageAsync(controller, List(limit: 1));

            clock.AdvanceSeconds(15 * 60 + 1);
            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 1, cursor: first.Cursor)));

            Assert.Equal((int)GamePlayerOrderErrorCode.InvalidCursor, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_CursorIsAKeysetPosition_NotBoundToAScope()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(db, controller, 2);
            var first = await PageAsync(controller, List(limit: 1));
            var foreignController = GamePlayerOrderTestContext.CreateController(db, userId: GamePlayerOrderTestContext.ForeignUserId);
            await foreignController.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001", playerId: "3003", accountId: "1002"));

            // 同一游标在其他角色/区服下仍可解析：只按该调用方自己的在途订单从游标位置继续，不会越过身份边界读到别人的订单。
            var otherArea = await PageAsync(controller, List(limit: 1, cursor: first.Cursor, playerId: "3002", areaId: "2002"));
            var otherAccount = await PageAsync(foreignController, List(limit: 1, cursor: first.Cursor, playerId: "3003"));

            Assert.Empty(otherArea.Ids);
            Assert.Null(otherArea.Cursor);
            Assert.Empty(otherAccount.Ids);
            Assert.Null(otherAccount.Cursor);
        }
    }

    [Fact]
    public async Task ListPending_CursorPositionOlderThanEveryOrder_ReturnsEmptyItems_AndNullCursor()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(db, controller, 2);
            // 游标只是 (创建时间, 内部键) 的键集位置：签名有效但没有更早的订单时返回空页，而不是报错。
            var beyond = new GamePlayerOrderCursorCodec(ContractOptions(), TimeProvider.System).Encode(1, 1);

            var page = await PageAsync(controller, List(limit: 1, cursor: beyond));

            Assert.Empty(page.Ids);
            Assert.Null(page.Cursor);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task ListPending_LimitOutOfBounds_ReturnsInvalidRequest(int limit)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: limit)));

            Assert.Equal((int)GamePlayerOrderErrorCode.InvalidRequest, ClientApiResultReader.Code(root));
        }
    }

    [Fact]
    public async Task ListPending_DefaultLimitTwenty_AndMaxHundred_Accepted()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            await CreateCurrencyOrdersAsync(db, controller, 3);

            var byDefault = await PageAsync(controller, List());
            var byMax = await PageAsync(controller, List(limit: 100));

            Assert.Equal(3, byDefault.Ids.Count);
            Assert.Equal(3, byMax.Ids.Count);
            Assert.Null(byDefault.Cursor);
        }
    }

    [Fact]
    public async Task ListPending_ScopesToOwnPlayerAreaAcrossEnvironments()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());
            var own = await CreateCurrencyOrdersAsync(db, controller, 2);
            await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001", playerId: "3002", areaId: "2002"));
            var foreignController = GamePlayerOrderTestContext.CreateController(db, userId: GamePlayerOrderTestContext.ForeignUserId);
            await foreignController.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001", playerId: "3003", accountId: "1002"));
            var otherEnvironment = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.OrderId == own[0]);
            otherEnvironment.Environment = GamePlayerOrderEnvironment.Release;
            await db.MainDb.Updateable(otherEnvironment).ExecuteCommandAsync();

            var page = await PageAsync(controller, List(limit: 10));

            Assert.Equal(new[] { own[1], own[0] }, page.Ids);
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.ListPendingOrders(List(limit: 10))));
            Assert.Equal(new[] { "sandbox", "release" }, data.GetProperty(nameof(GamePlayerOrderListPendingResponse.Items)).EnumerateArray().Select(x => x.GetProperty(nameof(GamePlayerOrderQueryResponse.Env)).GetString()));
        }
    }

    [Fact]
    public async Task ListPending_ForeignPlayerScope_ReturnsScopeMismatch()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, options: ContractOptions());

            var root = ClientApiResultReader.Read(await controller.ListPendingOrders(List(playerId: "3003")));

            Assert.Equal((int)GamePlayerOrderErrorCode.ScopeMismatch, ClientApiResultReader.Code(root));
        }
    }


    private static GamePlayerOrderOptions ContractOptions()
    {
        return new GamePlayerOrderOptions { CursorSigningKeys = { GamePlayerOrderTestContext.CursorKey } };
    }

    private static GamePlayerOrderListPendingRequest List(int? limit = null, string? cursor = null, string playerId = "3001", string areaId = "2001")
    {
        return new GamePlayerOrderListPendingRequest
        {
            PlayerId = playerId,
            AreaId = areaId,
            Limit = limit,
            Cursor = cursor,
            PackageId = CommerceTestContext.PackageId,
        };
    }

    private static async Task<PageView> PageAsync(GamePlayerOrderController controller, GamePlayerOrderListPendingRequest request)
    {
        var root = ClientApiResultReader.Read(await controller.ListPendingOrders(request));
        Assert.Equal(0, ClientApiResultReader.Code(root));
        var data = ClientApiResultReader.Data(root);
        var ids = data.GetProperty(nameof(GamePlayerOrderListPendingResponse.Items)).EnumerateArray().Select(item => item.GetProperty(nameof(GamePlayerOrderQueryResponse.OrderId)).GetString()!).ToList();
        var next = data.GetProperty("NextCursor");
        return new PageView(data, data.GetProperty("AsOf").GetInt64(), ids, next.ValueKind == JsonValueKind.Null ? null : next.GetString());
    }

    private static async Task<List<string>> CreateCurrencyOrdersAsync(ClientApiTestDb db, GamePlayerOrderController controller, int count)
    {
        var ids = new List<string>();
        for (var index = 1; index <= count; index++)
        {
            ids.Add(GamePlayerOrderTestContext.OrderIdOf(await controller.Create(
                GamePlayerOrderTestContext.Create(db.TestApplication.Id, productId: "100001"))));
        }

        return ids;
    }

    private static async Task SetStatusAsync(ClientApiTestDb db, string publicOrderId, GamePlayerOrderStatusEnum status)
    {
        var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.OrderId == publicOrderId);
        order.Status = status;
        await db.MainDb.Updateable(order).ExecuteCommandAsync();
    }


    private sealed record PageView(JsonElement Root, long AsOf, List<string> Ids, string? Cursor);
}
