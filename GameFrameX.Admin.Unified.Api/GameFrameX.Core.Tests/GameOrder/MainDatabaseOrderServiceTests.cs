using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Application.CommerceCenter.GameOrderFulfillment;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.GameOrder;

public sealed class MainDatabaseOrderServiceTests
{
    [Fact]
    public async Task DirectRefund_UsesOriginalOrder_AndRecordsAuthorizedReason()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var db = fixture.Db;
            db.InitBusinessTables(typeof(GamePurchaseOperatorRequestEntity));
            var direct = await fixture.CreatePaidOrderAsync();
            Assert.Equal(1, await fixture.CreateDispatcher().DispatchDueAsync("refund-fixture"));
            var ledger = await db.MainDb.Queryable<GameOrderFulfillmentEntity>().SingleAsync();
            Assert.Equal(direct.Id, ledger.OrderId);
            using (var authorization = db.AuthorizeAdmin("api/gameOrderFulfillment/refund"))
            {
                var service = new GameOrderFulfillmentService(db.Repository<GameOrderFulfillmentEntity>(), db.Repository<GameOrderEntity>(),
                    null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                ReadServiceTestAuthorization.Enter("api/gameOrderFulfillment/refund", 555991, db.TestApplication.Id);
                await Assert.ThrowsAnyAsync<Exception>(() => service.RefundAsync(new() { Id = ledger.Id, Reason = "unapproved actor" }));
                Assert.Equal(GameFrameX.Entity.Enum.OrderStatusEnum.Shipped, (await fixture.ReloadAsync(direct)).Status);
                var authorized = authorization.For("api/gameOrderFulfillment/refund", service);
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new() { Id = ledger.Id, Reason = "" }));
                Assert.Equal(0, await db.MainDb.Queryable<GamePurchaseOperatorRequestEntity>().CountAsync());
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new() { Id = direct.Id, Reason = "order id is not a ledger id" }));
                var reply = await authorized.RefundAsync(new() { Id = ledger.Id, Reason = "isolated reconciliation" });
                Assert.Equal(GameFrameX.Entity.Enum.OrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(direct)).Status);
                var audit = await db.MainDb.Queryable<GamePurchaseOperatorRequestEntity>().SingleAsync();
                Assert.Equal(direct.Id, audit.PurchaseOrderId);
                Assert.True(audit.OperatorId > 0);
                Assert.Equal("isolated reconciliation", audit.Reason);
                Assert.Equal(1, await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
            }
        }
    }

    [Fact]
    public async Task OrderPageAndSummary_UseBusinessFiltersWithinApplication()
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedAreaClassify(1);
            database.SeedArea(10, 1);
            database.SeedArea(11, 1);
            var order = database.SeedOrder(101, 201, 10, status: OrderStatusEnum.Shipped, amount: 100, providerTransactionId: "tx-101");
            database.MainDb.Updateable<GameOrderEntity>().SetColumns(x => x.AppleTransactionId == "apple-101").Where(x => x.Id == 101).ExecuteCommand();
            database.SeedOrder(102, 202, 11, status: OrderStatusEnum.Unpaid, amount: 50, providerTransactionId: "tx-102");
            using (var authorization = database.AuthorizeAdmin("api/gameOrder/page", "api/gameOrder/summary"))
            {
                var service = new GameOrderService(new SqlSugarRepository<GameOrderEntity>
                {
                    Context = database.MainDb,
                }, null!, new CurrentUserContext(new HttpContextAccessor()));
                Assert.Equal(order.Id, Assert.Single((await authorization.For("api/gameOrder/page", service).PageAsync(new() { AreaId = 10 })).Items).Id);
                var summary = await authorization.For("api/gameOrder/summary", service).SummaryAsync(new() { AreaId = 10 });
                Assert.Equal(1, summary.TotalCount);
                Assert.Equal(100, summary.TotalAmount);
                Assert.Equal(1, summary.PaidCount);
                await Assert.ThrowsAnyAsync<Exception>(() => service.AddAsync(new()));
            }
        }
    }

    [Fact]
    public async Task FulfillmentExport_FiltersMainDatabaseAndRejectsDirectCreation()
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedAreaClassify(1);
            database.SeedArea(10, 1);
            database.SeedArea(11, 1);
            database.SeedOrder(101, 201, 10);
            database.InitBusinessTables(typeof(GameOrderFulfillmentEntity));
            database.MainDb.Insertable(new GameOrderFulfillmentEntity
            {
                Id = 301, ApplicationId = database.TestApplication.Id, OrderId = 101, AreaId = 10, PlayerId = "201", IdempotencyKey = "purchase:101",
                PayChannel = "google", ProviderTransactionId = "tx-101", AccountId = "100", ItemsJson = "[]",
                Type = FulfillmentTypeEnum.Purchase, Status = FulfillmentStatusEnum.Success,
            }).ExecuteCommand();
            using (var authorization = database.AuthorizeAdmin("api/gameOrderFulfillment/export", "api/gameOrderFulfillment/page"))
            {
                var service = new GameOrderFulfillmentService(
                    new SqlSugarRepository<GameOrderFulfillmentEntity> { Context = database.MainDb },
                    new SqlSugarRepository<GameOrderEntity> { Context = database.MainDb },
                    null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                Assert.Single(await authorization.For("api/gameOrderFulfillment/export", service).ExportAsync(new() { AreaId = 10 }));
                Assert.Empty(await authorization.For("api/gameOrderFulfillment/export", service).ExportAsync(new() { AreaId = 11 }));
                await Assert.ThrowsAnyAsync<Exception>(() => service.AddAsync(new()));
            }
        }
    }
}
