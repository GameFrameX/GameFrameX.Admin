using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameOrder;

/// <summary>回环接收端分别记录发放请求与实际授予；PG 写入故障验证采购结算原子性。</summary>
public sealed class PurchaseRecoveryPostgresTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public PurchaseRecoveryPostgresTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    [SkippableTheory]
    [InlineData("success")]
    [InlineData("reject")]
    [InlineData("receipt-lost")]
    [InlineData("malformed")]
    [InlineData("before-order")]
    [InlineData("before-recharge")]
    [InlineData("before-ledger-success")]
    public async Task Purchase_RetriesAndReconcilesOneIntent(string fault)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            GameFrameX.Core.SqlSugar.SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            using (var db = new SqlSugarScope(config))
            {
                db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameOrderEntity, GameOrderFulfillmentEntity>();
                var builder = WebApplication.CreateBuilder();
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                await using (var receiver = builder.Build())
                {
                    var requests = new List<string>();
                    var grants = new HashSet<string>();
                    var queries = 0;
                    long orderId = 0;
                    receiver.MapPost("/game/api/{action}", async (HttpContext context, string action) =>
                    {
                        var data = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(context.Request.Body);
                        var fields = new Dictionary<string, JsonElement>(data!, StringComparer.OrdinalIgnoreCase);
                        var key = fields["IdempotencyKey"].GetString()!;
                        Assert.Equal(orderId, fields["OrderId"].GetInt64());
                        if (action == "query_player_send_item")
                        {
                            queries++;
                            await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(new { Granted = grants.Contains(key), OrderId = queries == 1 ? orderId + 1 : orderId, IdempotencyKey = key }) });
                            return;
                        }
                        Assert.Equal("req_player_send_item", action);
                        requests.Add(key);
                        if (fault == "reject" && requests.Count == 1)
                        {
                            await context.Response.WriteAsJsonAsync(new { code = 1, message = "明确拒绝" });
                            return;
                        }
                        grants.Add(key);
                        if (fault == "receipt-lost") { context.Abort(); return; }
                        if (fault == "malformed") { await context.Response.WriteAsync("unreadable"); return; }
                        await context.Response.WriteAsJsonAsync(new { code = 0, data = "{}" });
                    });
                    await receiver.StartAsync();
                    orderId = await GameOrderShipServiceTests.SeedOrderAsync(db, OrderStatusEnum.NotShipped, receiver.Urls.Single());
                    Assert.Empty(await db.Queryable<GameOrderFulfillmentEntity>().ToListAsync());
                    Assert.Equal(OrderStatusEnum.NotShipped, (await db.Queryable<GameOrderEntity>().SingleAsync()).Status);
                    Assert.Equal(0, (await db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
                    Assert.Empty(requests);
                    Assert.Empty(grants);
                    var service = new GameOrderShipService(db, new LoopbackClientFactory());
                    var table = fault switch
                    {
                        "before-order" => "game_order_entity",
                        "before-recharge" => "game_role_entity",
                        "before-ledger-success" => "game_order_fulfillment_entity",
                        _ => null,
                    };
                    if (table != null)
                    {
                        var predicate = fault == "before-ledger-success" ? " WHEN (NEW.status = 2)" : "";
                        db.Ado.ExecuteCommand("CREATE FUNCTION reject_write() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$");
                        db.Ado.ExecuteCommand($"CREATE TRIGGER reject_write BEFORE UPDATE ON {table} FOR EACH ROW{predicate} EXECUTE FUNCTION reject_write()");
                    }
                    async Task Facts(FulfillmentStatusEnum status, bool shipped, int received, int granted)
                    {
                        var ledger = await db.Queryable<GameOrderFulfillmentEntity>().SingleAsync();
                        var order = await db.Queryable<GameOrderEntity>().SingleAsync();
                        var role = await db.Queryable<GameRoleEntity>().SingleAsync();
                        var key = ledger.IdempotencyKey;
                        _output.WriteLine(JsonSerializer.Serialize(new { fault, requestCount = requests.Count, actualGrantCount = grants.Count,
                            ledgerStatus = ledger.Status.ToString(), orderStatus = order.Status.ToString(), recharge = role.AllRecharge, key }));
                        Assert.Equal(status, ledger.Status);
                        Assert.Equal(shipped ? OrderStatusEnum.Shipped : OrderStatusEnum.NotShipped, order.Status);
                        Assert.Equal(shipped ? 100 : 0, role.AllRecharge);
                        Assert.Equal(received, requests.Count);
                        Assert.Equal(granted, grants.Count);
                        Assert.False(string.IsNullOrWhiteSpace(key));
                        Assert.All(requests, sent => Assert.Equal(key, sent));
                    }
                    if (table != null)
                    {
                        await Assert.ThrowsAnyAsync<Exception>(() => service.ShipAsync(orderId, true));
                        await Facts(FulfillmentStatusEnum.GrantConfirmed, false, 1, 1);
                        await Assert.ThrowsAnyAsync<Exception>(() => service.ShipAsync(orderId, true));
                        await Facts(FulfillmentStatusEnum.GrantConfirmed, false, 1, 1);
                        db.Ado.ExecuteCommand($"DROP TRIGGER reject_write ON {table}");
                        Assert.True((await service.ReconcilePurchaseAsync(orderId)).IsSuccess);
                    }
                    else { if (fault is "receipt-lost" or "malformed")
                    {
                        await Assert.ThrowsAnyAsync<Exception>(() => service.ShipAsync(orderId, true));
                        await Facts(FulfillmentStatusEnum.AwaitingConfirmation, false, 1, 1);
                        Assert.False((await service.ShipAsync(orderId, true)).IsSuccess);
                        await Facts(FulfillmentStatusEnum.AwaitingConfirmation, false, 1, 1);
                        Assert.False((await service.CompensateAsync(orderId, "待核对", 42)).IsSuccess);
                        await Facts(FulfillmentStatusEnum.AwaitingConfirmation, false, 1, 1);
                        Assert.False((await service.ReconcilePurchaseAsync(orderId)).IsSuccess);
                        await Facts(FulfillmentStatusEnum.AwaitingConfirmation, false, 1, 1);
                        Assert.True((await service.ReconcilePurchaseAsync(orderId)).IsSuccess);
                        Assert.Equal(2, queries);
                    }
                    else
                    {
                        if (fault == "reject")
                        {
                            Assert.False((await service.ShipAsync(orderId, true)).IsSuccess);
                            await Facts(FulfillmentStatusEnum.Failed, false, 1, 0);
                        }
                        Assert.True((await service.ShipAsync(orderId, true)).IsSuccess);
                    } }
                    await Facts(FulfillmentStatusEnum.Success, true, fault == "reject" ? 2 : 1, 1);
                    Assert.True((await service.ShipAsync(orderId, true)).IsSuccess);
                    await Facts(FulfillmentStatusEnum.Success, true, fault == "reject" ? 2 : 1, 1);
                }
            }
        }
    }

    private sealed class LoopbackClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new SocketsHttpHandler { UseProxy = false });
    }
}
