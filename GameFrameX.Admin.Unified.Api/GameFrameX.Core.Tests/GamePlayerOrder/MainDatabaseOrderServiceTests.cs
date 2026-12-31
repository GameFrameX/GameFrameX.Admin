using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Export;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

public sealed class MainDatabaseOrderServiceTests
{
    [Fact]
    public async Task DirectRefund_UsesLedgerId_AndFreezesPurchaseWithAuthorizedReason()
    {
        using (var fixture = await GamePlayerOrderFulfillmentFixture.CreateAsync())
        {
            var db = fixture.Db;
            var direct = await fixture.CreatePaidOrderAsync();
            var ledger = await fixture.LedgerAsync(direct);
            Assert.Equal(direct.Id, ledger.OrderId);
            using (var authorization = db.AuthorizeAdmin("api/gamePlayerOrderFulfillment/refund"))
            {
                var service = new GamePlayerOrderFulfillmentService(db.Repository<GamePlayerOrderFulfillmentEntity>(), db.Repository<GamePlayerOrderEntity>(),
                    fixture.Intents, fixture.Dispatcher, fixture.Refunds, null!, new CurrentUserContext(new HttpContextAccessor()));
                ReadServiceTestAuthorization.Enter("api/gamePlayerOrderFulfillment/refund", 555991, db.TestApplication.Id);
                await Assert.ThrowsAnyAsync<Exception>(() => service.RefundAsync(new GamePlayerOrderFulfillmentActionRequest { Id = ledger.Id, Reason = "unapproved actor" }));
                Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(direct)).Status);
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, (await fixture.LedgerAsync(direct)).Status);
                var authorized = authorization.For("api/gamePlayerOrderFulfillment/refund", service);
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new GamePlayerOrderFulfillmentActionRequest { Id = ledger.Id, Reason = "" }));
                Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await fixture.ReloadAsync(direct)).Status);
                await Assert.ThrowsAnyAsync<Exception>(() => authorized.RefundAsync(new GamePlayerOrderFulfillmentActionRequest { Id = direct.Id, Reason = "order id is not a ledger id" }));
                var reply = await authorized.RefundAsync(new GamePlayerOrderFulfillmentActionRequest { Id = ledger.Id, Reason = "isolated reconciliation" });

                Assert.Equal(direct.Id, reply.OrderId);
                Assert.Equal(GamePlayerOrderFulfillmentTypeEnum.Refund, reply.Type);
                Assert.Equal(GamePlayerOrderStatusEnum.InitiateRefund, (await fixture.ReloadAsync(direct)).Status);
                var refund = await fixture.Intents.FindRefundAsync(fixture.ApplicationId, direct.Id);
                Assert.NotNull(refund);
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Pending, refund!.Status);
                Assert.Equal("isolated reconciliation", refund.FailureReason);
                Assert.True(refund.OperatorId > 0);
                var purchase = await fixture.LedgerAsync(direct);
                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, purchase.Status);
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
            var order = database.SeedOrder(101, 201, 10, status: GamePlayerOrderStatusEnum.Shipped, amount: 100, providerTransactionId: "tx-101");
            database.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(x => x.AppleTransactionId == "apple-101").Where(x => x.Id == 101).ExecuteCommand();
            database.SeedOrder(102, 202, 11, status: GamePlayerOrderStatusEnum.Unpaid, amount: 50, providerTransactionId: "tx-102");
            using (var authorization = database.AuthorizeAdmin("api/gamePlayerOrder/page", "api/gamePlayerOrder/summary"))
            {
                var service = new GamePlayerOrderService(new SqlSugarRepository<GamePlayerOrderEntity>
                {
                    Context = database.MainDb
                }, null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                Assert.Equal(order.Id, Assert.Single((await authorization.For("api/gamePlayerOrder/page", service).PageAsync(new GamePlayerOrderPageRequest { AreaId = 10 })).Items).Id);
                var summary = await authorization.For("api/gamePlayerOrder/summary", service).SummaryAsync(new GamePlayerOrderPageRequest { AreaId = 10 });
                Assert.Equal(1, summary.TotalCount);
                Assert.Equal(100, summary.TotalAmount);
                Assert.Equal(1, summary.PaidCount);
            }
        }
    }

    [Theory]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Success, null, null, "settled")]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Review, "refund-freeze", null, "blocked")]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Review, "not-sent-exhausted", null, "redeliverable")]
    [InlineData(GamePlayerOrderFulfillmentStatusEnum.Review, "not-sent-exhausted", "legacy-history", "reconcile-only")]
    public async Task FulfillmentDisposition_PageAndDetailMatchExport(GamePlayerOrderFulfillmentStatusEnum status, string? reason, string? history, string expected)
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedAreaClassify(1);
            database.SeedArea(10, 1);
            database.SeedArea(11, 1);
            database.SeedPackage(6001, "orders.fixture", database.TestApplication.Id);
            database.SeedOrder(101, 201, 10);
            database.InitBusinessTables(typeof(GamePlayerOrderFulfillmentEntity));
            database.MainDb.Insertable(new GamePlayerOrderFulfillmentEntity
            {
                Id = 301, ApplicationId = database.TestApplication.Id, OrderId = 101, AreaId = 10, PlayerId = "201", IdempotencyKey = "purchase:101",
                PayChannel = "google", ProviderTransactionId = "tx-101", AccountId = "100", ItemsJson = "[]", Amount = 100,
                Type = GamePlayerOrderFulfillmentTypeEnum.Purchase, Status = status, FailureReason = reason!, ConsumedNegativeReceipts = history, NextRetryAt = 1800000000,
                AttemptCount = 4, FirstAttemptAt = 1800000000, ReceiptId = "receipt-101", CommittedAt = 1800000001, LeaseUntil = 0
            }).ExecuteCommand();
            using (var authorization = database.AuthorizeAdmin("api/gamePlayerOrderFulfillment/export", "api/gamePlayerOrderFulfillment/page", "api/gamePlayerOrderFulfillment/detail"))
            {
                var service = new GamePlayerOrderFulfillmentService(
                    new SqlSugarRepository<GamePlayerOrderFulfillmentEntity> { Context = database.MainDb },
                    new SqlSugarRepository<GamePlayerOrderEntity> { Context = database.MainDb },
                    null!, null!, null!, null!, new CurrentUserContext(new HttpContextAccessor()));
                var page = await authorization.For("api/gamePlayerOrderFulfillment/page", service).PageAsync(new GamePlayerOrderFulfillmentPageRequest { AreaId = 10 });
                var detail = await authorization.For("api/gamePlayerOrderFulfillment/detail", service).GetAsync(new BaseIdRequest { Id = 301 });
                foreach (var row in new[] { Assert.Single(page.Items), detail })
                {
                    Assert.Equal(expected, row.Disposition);
                    Assert.DoesNotContain("legacy-history", global::System.Text.Json.JsonSerializer.Serialize(row));
                }

                var exported = await authorization.For("api/gamePlayerOrderFulfillment/export", service).ExportAsync(new DataExportRequest<GamePlayerOrderFulfillmentPageRequest>
                {
                    Query = new GamePlayerOrderFulfillmentPageRequest { AreaId = 10 },
                    Columns = new List<ExportColumnRequest> { new() { Field = "OrderId" }, new() { Field = "ItemsJson" } }
                });
                using (var stream = Assert.IsType<Microsoft.AspNetCore.Mvc.FileStreamResult>(exported).FileStream)
                {
                    var cells = Assert.Single(MiniExcelLibs.MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>());
                    Assert.Equal("101", Assert.Single(cells).Value.ToString());
                    Assert.Contains("OrderId", cells.Keys);
                }

                Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(await authorization.For("api/gamePlayerOrderFulfillment/export", service).ExportAsync(new DataExportRequest<GamePlayerOrderFulfillmentPageRequest>
                {
                    Query = new GamePlayerOrderFulfillmentPageRequest { AreaId = 11 },
                    Columns = new List<ExportColumnRequest> { new() { Field = "OrderId" } }
                }));
            }
        }
    }
}