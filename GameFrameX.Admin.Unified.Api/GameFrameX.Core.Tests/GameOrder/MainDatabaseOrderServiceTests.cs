using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Application.CommerceCenter.GameOrderFulfillment;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.GameOrder;

public sealed class MainDatabaseOrderServiceTests
{
    [Fact]
    public async Task DirectRefund_UsesLedgerId_AndFreezesPurchaseWithAuthorizedReason()
    {
        using (var fixture = await PurchaseOrderFulfillmentFixture.CreateAsync())
        {
            var db = fixture.Db;
            var direct = await fixture.CreatePaidOrderAsync();
            var ledger = await fixture.LedgerAsync(direct);
            Assert.Equal(direct.Id, ledger.OrderId);
            using (var authorization = db.AuthorizeAdmin("api/gameOrderFulfillment/refund"))
            {
                var service = new GameOrderFulfillmentService(db.Repository<GameOrderFulfillmentEntity>(), db.Repository<GameOrderEntity>(),
                    fixture.Intents, fixture.Dispatcher, fixture.Refunds, null!, new CurrentUserContext(new HttpContextAccessor()));
                ReadServiceTestAuthorization.Enter("api/gameOrderFulfillment/refund", 555991, db.TestApplication.Id);
                await Assert.ThrowsAnyAsync<Exception>(() => service.RefundAsync(new() { Id = ledger.Id, Reason = "unapproved actor" }));
                Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.ReloadAsync(direct)).Status);
                Assert.Equal(FulfillmentStatusEnum.Pending, (await fixture.LedgerAsync(direct)).Status);
                var authorized = authorization.For("api/gameOrderFulfillment/refund", service);
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new() { Id = ledger.Id, Reason = "" }));
                Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.ReloadAsync(direct)).Status);
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new() { Id = direct.Id, Reason = "order id is not a ledger id" }));
                var reply = await authorized.RefundAsync(new() { Id = ledger.Id, Reason = "isolated reconciliation" });

                Assert.Equal(direct.Id, reply.OrderId);
                Assert.Equal(FulfillmentTypeEnum.Refund, reply.Type);
                Assert.Equal(OrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(direct)).Status);
                var refund = await fixture.Intents.FindRefundAsync(fixture.ApplicationId, direct.Id);
                Assert.NotNull(refund);
                Assert.Equal(FulfillmentStatusEnum.Pending, refund!.Status);
                Assert.Equal("isolated reconciliation", refund.FailureReason);
                Assert.True(refund.OperatorId > 0);
                var purchase = await fixture.LedgerAsync(direct);
                Assert.Equal(FulfillmentStatusEnum.Review, purchase.Status);
                Assert.Equal("refund-freeze", purchase.FailureReason);
                Assert.Equal(0, fixture.GameServer.GrantCalls);
                Assert.Equal(0, fixture.GameServer.RevokeCalls);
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
            database.SeedPackage(6001, "orders.fixture", database.TestApplication.Id);
            var order = database.SeedOrder(101, 201, 10, status: OrderStatusEnum.Shipped, amount: 100, providerTransactionId: "tx-101");
            database.MainDb.Updateable<GameOrderEntity>().SetColumns(x => x.AppleTransactionId == "apple-101").Where(x => x.Id == 101).ExecuteCommand();
            database.SeedOrder(102, 202, 11, status: OrderStatusEnum.Unpaid, amount: 50, providerTransactionId: "tx-102");
            using (var authorization = database.AuthorizeAdmin("api/gameOrder/page", "api/gameOrder/summary"))
            {
                var service = new GameOrderService(new SqlSugarRepository<GameOrderEntity>
                {
                    Context = database.MainDb,
                }, null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                Assert.Equal(order.Id, Assert.Single((await authorization.For("api/gameOrder/page", service).PageAsync(new() { AreaId = 10 })).Items).Id);
                var summary = await authorization.For("api/gameOrder/summary", service).SummaryAsync(new() { AreaId = 10 });
                Assert.Equal(1, summary.TotalCount);
                Assert.Equal(100, summary.TotalAmount);
                Assert.Equal(1, summary.PaidCount);
            }
        }
    }

    [Theory]
    [InlineData(FulfillmentStatusEnum.Success, null, null, "settled")]
    [InlineData(FulfillmentStatusEnum.Review, "refund-freeze", null, "blocked")]
    [InlineData(FulfillmentStatusEnum.Review, "not-sent-exhausted", null, "redeliverable")]
    [InlineData(FulfillmentStatusEnum.Review, "not-sent-exhausted", "legacy-history", "reconcile-only")]
    public async Task FulfillmentDisposition_PageAndDetailMatchExport(FulfillmentStatusEnum status, string? reason, string? history, string expected)
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedAreaClassify(1);
            database.SeedArea(10, 1);
            database.SeedArea(11, 1);
            database.SeedPackage(6001, "orders.fixture", database.TestApplication.Id);
            database.SeedOrder(101, 201, 10);
            database.InitBusinessTables(typeof(GameOrderFulfillmentEntity));
            database.MainDb.Insertable(new GameOrderFulfillmentEntity
            {
                Id = 301, ApplicationId = database.TestApplication.Id, OrderId = 101, AreaId = 10, PlayerId = "201", IdempotencyKey = "purchase:101",
                PayChannel = "google", ProviderTransactionId = "tx-101", AccountId = "100", ItemsJson = "[]", Amount = 100,
                Type = FulfillmentTypeEnum.Purchase, Status = status, FailureReason = reason!, ConsumedNegativeReceipts = history, NextRetryAt = 1800000000,
                AttemptCount = 4, FirstAttemptAt = 1800000000, ReceiptId = "receipt-101", CommittedAt = 1800000001, LeaseUntil = 0,
            }).ExecuteCommand();
            using (var authorization = database.AuthorizeAdmin("api/gameOrderFulfillment/export", "api/gameOrderFulfillment/page", "api/gameOrderFulfillment/detail"))
            {
                var service = new GameOrderFulfillmentService(
                    new SqlSugarRepository<GameOrderFulfillmentEntity> { Context = database.MainDb },
                    new SqlSugarRepository<GameOrderEntity> { Context = database.MainDb },
                    null!, null!, null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                var page = await authorization.For("api/gameOrderFulfillment/page", service).PageAsync(new() { AreaId = 10 });
                var detail = await authorization.For("api/gameOrderFulfillment/detail", service).GetAsync(new() { Id = 301 });
                foreach (var row in new[] { Assert.Single(page.Items), detail })
                {
                    Assert.Equal(expected, row.Disposition);
                    Assert.DoesNotContain("legacy-history", global::System.Text.Json.JsonSerializer.Serialize(row));
                }
                var exported = await authorization.For("api/gameOrderFulfillment/export", service).ExportAsync(new()
                {
                    Query = new() { AreaId = 10 },
                    Columns = new() { new() { Field = "OrderId" }, new() { Field = "ItemsJson" } },
                });
                using (var stream = Assert.IsType<Microsoft.AspNetCore.Mvc.FileStreamResult>(exported).FileStream)
                {
                    var cells = Assert.Single(MiniExcelLibs.MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>());
                    Assert.Equal("101", Assert.Single(cells).Value.ToString());
                    Assert.Contains("OrderId", cells.Keys);
                }
                Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(await authorization.For("api/gameOrderFulfillment/export", service).ExportAsync(new()
                {
                    Query = new() { AreaId = 11 },
                    Columns = new() { new() { Field = "OrderId" } },
                }));
            }
        }
    }
}
