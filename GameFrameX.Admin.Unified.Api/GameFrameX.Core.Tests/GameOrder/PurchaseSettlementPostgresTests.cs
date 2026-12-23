using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameOrder;

/// <summary>重建旧账快照，与原始附件及新写入场景分别标识。接收器独立记录出站、授予和扣回。</summary>
[Collection("MenuSeedCatalog")]
public sealed class PurchaseSettlementPostgresTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public PurchaseSettlementPostgresTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    [SkippableFact]
    public async Task MissingProtocolCannotDispatchOrSettle()
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            await fixture.SeedLedgerAsync(FulfillmentStatusEnum.GrantConfirmed, null);
            await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.ReconcilePurchaseAsync(fixture.Order.Id));
            Assert.Empty(fixture.Grants);
            Assert.Equal(OrderStatusEnum.NotShipped, (await fixture.Db.Queryable<GameOrderEntity>().SingleAsync()).Status);
        }
    }

    [SkippableTheory]
    [InlineData(false, "refund-first")]
    [InlineData(false, "confirm-first")]
    [InlineData(false, "repeat")]
    [InlineData(true, "refund-first")]
    [InlineData(true, "confirm-first")]
    [InlineData(true, "repeat")]
    [InlineData(false, "parallel")]
    [InlineData(true, "parallel")]
    public async Task RefundIntent_ConvergesAfterPurchaseConfirmation(bool confirmed, string sequence)
    {
        await using (var fixture = await SettlementFixture.StartAsync())
        {
            var order = fixture.Order;
            var key = $"purchase:{order.ApplicationId}:{order.Id}";
            using (var sender = new HttpClient(new SocketsHttpHandler { UseProxy = false }))
            {
                using (var seed = await sender.PostAsJsonAsync(fixture.Url + "/game/api/req_player_send_item", new { OrderId = order.Id, IdempotencyKey = key }))
                {
                    seed.EnsureSuccessStatusCode();
                    await fixture.SeedLedgerAsync(confirmed ? FulfillmentStatusEnum.GrantConfirmed : FulfillmentStatusEnum.AwaitingConfirmation, "keyed");
                    fixture.TrustReceipt = true;
                    using (var other = new SqlSugarClient(fixture.Db.CurrentConnectionConfig))
                    {
                        var refund = new GameOrderShipService(other, new LoopbackFactory());
                        await Observation("initial", null);
                        if (sequence == "parallel")
                        {
                            var results = await Task.WhenAll(fixture.Service.ReconcilePurchaseAsync(order.Id), refund.RefundAsync(order.Id));
                            Assert.Contains(results, result => result.IsSuccess);
                            await Observation("parallel", string.Join(",", results.Select(item => item.IsSuccess)));
                        }
                        else { if (sequence == "confirm-first")
                        {
                            Assert.True((await fixture.Service.ReconcilePurchaseAsync(order.Id)).IsSuccess);
                            Assert.Equal(101, (await fixture.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
                            await Observation("confirmation", "success");
                            Assert.True((await refund.RefundAsync(order.Id)).IsSuccess);
                        }
                        else
                        {
                            Assert.Equal(confirmed, (await refund.RefundAsync(order.Id)).IsSuccess);
                            await Observation("first-refund", confirmed ? "success" : "pending");
                            if (sequence == "repeat")
                            {
                                Assert.Equal(confirmed, (await refund.RefundAsync(order.Id)).IsSuccess);
                                await Observation("repeat-refund", confirmed ? "success" : "pending");
                            }
                            Assert.True((await fixture.Service.ReconcilePurchaseAsync(order.Id)).IsSuccess);
                        } }
                        Assert.True((await refund.RefundAsync(order.Id)).IsSuccess);
                        Assert.Equal(OrderStatusEnum.Refunded, (await fixture.Db.Queryable<GameOrderEntity>().SingleAsync()).Status);
                        Assert.Equal(0, (await fixture.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
                        var rows = await fixture.Db.Queryable<GameOrderFulfillmentEntity>().OrderBy(row => row.Type).ToListAsync();
                        Assert.Equal(new[] { FulfillmentTypeEnum.Purchase, FulfillmentTypeEnum.Refund }, rows.Select(row => row.Type));
                        Assert.All(rows, row => Assert.Equal(FulfillmentStatusEnum.Success, row.Status));
                        Assert.Equal(1, fixture.SendRequests);
                        Assert.Single(fixture.Grants);
                        Assert.Equal(1, fixture.RevokeRequests);
                        Assert.Single(fixture.Revokes);
                        await Observation("terminal-replay", "success");

                        async Task Observation(string stage, string? result)
                        {
                            var snapshot = await fixture.Db.Queryable<GameOrderFulfillmentEntity>().OrderBy(row => row.Type).ToListAsync();
                            var persisted = await fixture.Db.Queryable<GameOrderEntity>().SingleAsync();
                            var role = await fixture.Db.Queryable<GameRoleEntity>().SingleAsync();
                            _output.WriteLine(JsonSerializer.Serialize(new { confirmed, sequence, stage, result, order = persisted.Status.ToString(),
                                recharge = role.AllRecharge, purchase = snapshot[0].Status.ToString(), refund = snapshot.ElementAtOrDefault(1)?.Status.ToString(),
                                requestCount = fixture.SendRequests, actualGrantCount = fixture.Grants.Count, revokeRequests = fixture.RevokeRequests, actualRevokeCount = fixture.Revokes.Count }));
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task ConfirmedPurchase_RefundSettlesOnceAfterNormalShipping()
    {
        await using (var f = await SettlementFixture.StartAsync())
        {
            Assert.True((await f.Service.ShipAsync(f.Order.Id, true)).IsSuccess);
            Assert.Equal(101, (await f.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            Assert.True((await f.Service.RefundAsync(f.Order.Id)).IsSuccess);
            Assert.True((await f.Service.RefundAsync(f.Order.Id)).IsSuccess);
            Assert.Equal(OrderStatusEnum.Refunded, (await f.Db.Queryable<GameOrderEntity>().SingleAsync()).Status);
            Assert.Equal(0, (await f.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            var ledgers = await f.Db.Queryable<GameOrderFulfillmentEntity>().OrderBy(row => row.Type).ToListAsync();
            Assert.Equal(new[] { FulfillmentTypeEnum.Purchase, FulfillmentTypeEnum.Refund }, ledgers.Select(row => row.Type));
            Assert.All(ledgers, row => Assert.Equal(FulfillmentStatusEnum.Success, row.Status));
            Assert.Single(f.Grants);
            Assert.Single(f.Revokes);
            Assert.Equal(1, f.SendRequests);
            Assert.Equal(1, f.RevokeRequests);
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_FinalNotGranted_ReusesKeyOnlyOnExplicitRetry(bool refundFirst)
    {
        await using (var f = await SettlementFixture.StartAsync())
        {
            await f.SeedLedgerAsync(FulfillmentStatusEnum.Pending, "keyed");
            Assert.False((await f.Service.ReconcilePurchaseAsync(f.Order.Id)).IsSuccess);
            if (refundFirst) { Assert.False((await f.Service.RefundAsync(f.Order.Id)).IsSuccess); }
            f.TrustReceipt = true;
            Assert.True((await f.Service.ReconcilePurchaseAsync(f.Order.Id)).IsSuccess);
            Assert.Empty(f.Grants);
            Assert.Empty(f.Revokes);
            if (refundFirst)
            {
                Assert.Equal(OrderStatusEnum.Voided, (await f.Db.Queryable<GameOrderEntity>().SingleAsync()).Status);
                Assert.Equal(FulfillmentStatusEnum.Voided, (await f.Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync(row => row.Type == FulfillmentTypeEnum.Refund)).Status);
                Assert.Equal(0, (await f.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            }
            else
            {
                var prior = await f.Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync();
                Assert.Equal(FulfillmentStatusEnum.Failed, prior.Status);
                Assert.False((await f.Service.ShipAsync(f.Order.Id, true)).IsSuccess);
                Assert.Equal(0, f.SendRequests);
                Assert.True((await f.Service.CompensateAsync(f.Order.Id, "核对后重试", 71)).IsSuccess);
                Assert.Equal(prior.IdempotencyKey, Assert.Single(f.Grants));
                Assert.Equal(1, f.SendRequests);
                Assert.Equal(101, (await f.Db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            }
        }
    }

    private sealed class LoopbackFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new SocketsHttpHandler { UseProxy = false });
    }

    private sealed class SettlementFixture : IAsyncDisposable
    {
        private readonly PostgresTestDatabase _pg;
        private readonly WebApplication _receiver;
        internal SqlSugarClient Db { get; }
        internal GameOrderShipService Service { get; }
        internal GameOrderEntity Order { get; private set; } = null!;
        internal long Role => long.Parse(Order.PlayerId);
        internal string Url => _receiver.Urls.Single();
        internal int SendRequests;
        internal int RevokeRequests;
        internal bool TrustReceipt;
        internal readonly HashSet<string> Grants = new();
        internal readonly HashSet<string> Revokes = new();

        private SettlementFixture(PostgresTestDatabase pg)
        {
            _pg = pg;
            var config = pg.BuildDbConfig("main", false);
            GameFrameX.Core.SqlSugar.SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            Db = new SqlSugarClient(config);
            Db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameOrderEntity, GameOrderFulfillmentEntity, SystemLogOperationEntity>();
            Service = new GameOrderShipService(Db, new LoopbackFactory());
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            _receiver = builder.Build();
            _receiver.MapPost("/game/api/{action}", async (HttpContext context, string action) =>
            {
                var payload = await context.Request.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
                var fields = new Dictionary<string, JsonElement>(payload!, StringComparer.OrdinalIgnoreCase);
                var key = fields.TryGetValue("IdempotencyKey", out var value) ? value.GetString() : null;
                object data;
                switch (action)
                {
                    case "req_player_send_item":
                        SendRequests++; Grants.Add(key ?? throw new InvalidDataException()); data = new { }; break;
                    case "req_player_refund_order":
                        RevokeRequests++; Assert.False(string.IsNullOrWhiteSpace(key)); Revokes.Add(key!); data = new { }; break;
                    case "query_player_send_item":
                        data = new { OrderId = TrustReceipt ? Order.Id : 0, IdempotencyKey = key, Order.ApplicationId, RoleId = Role, Order.Amount, ReceiptId = "synthetic-receipt", Granted = Grants.Contains(key ?? throw new InvalidDataException()), Final = TrustReceipt }; break;
                    default: throw new InvalidOperationException(action);
                }
                await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(data) });
            });
        }

        internal static async Task<SettlementFixture> StartAsync()
        {
            Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
            var f = new SettlementFixture(pg!);
            await f._receiver.StartAsync();
            var id = await GameOrderShipServiceTests.SeedOrderAsync(f.Db, OrderStatusEnum.NotShipped, f.Url);
            await f.Db.Updateable<GameOrderEntity>().SetColumns(row => row.Amount == 101).Where(row => row.Id == id).ExecuteCommandAsync();
            f.Order = await f.Db.Queryable<GameOrderEntity>().SingleAsync();
            return f;
        }

        internal async Task SeedLedgerAsync(FulfillmentStatusEnum state, string? protocol)
        {
            var row = new GameOrderFulfillmentEntity { Id = Order.Id + 10, ApplicationId = Order.ApplicationId, OrderId = Order.Id,
                PlayerId = Order.PlayerId, AreaId = Order.AreaId, AccountId = Order.AccountId, Amount = Order.Amount, PayChannel = "google",
                Type = FulfillmentTypeEnum.Purchase, Status = state, IdempotencyKey = $"purchase:{Order.ApplicationId}:{Order.Id}" };
            ReadServiceTestAuthorization.Insert(Db, row);
            await Db.Updateable<GameOrderFulfillmentEntity>().SetColumns(item => new GameOrderFulfillmentEntity
                { DispatchProtocol = protocol, ReceiverReceipt = null }).Where(item => item.Id == row.Id).ExecuteCommandAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await _receiver.DisposeAsync(); Db.Dispose(); _pg.Dispose();
        }
    }
}
