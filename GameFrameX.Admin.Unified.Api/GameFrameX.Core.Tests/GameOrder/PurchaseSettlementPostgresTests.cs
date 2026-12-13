using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Application.OwnershipMigration;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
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

    [SkippableTheory]
    [InlineData("receipt-lost", false, false)]
    [InlineData("before-order", false, false)]
    [InlineData("before-recharge", true, false)]
    [InlineData("before-ledger-success", true, true)]
    public async Task LegacyFailed_UpgradeFreezesUntilMatchingEvidence(string fault, bool shipped, bool credited)
    {
        await using var fixture = await SettlementFixture.StartAsync();
        var db = fixture.Db;
        var order = fixture.Order;
        using var sender = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        using var seeded = await sender.PostAsJsonAsync(fixture.Url + "/game/api/req_player_send_item", new { OrderId = order.Id });
        seeded.EnsureSuccessStatusCode();
        await fixture.SeedLedgerAsync(FulfillmentStatusEnum.Failed, null);
        // 旧存储键由渠道与交易流水组成；902c115e 发往接收器的请求没有携带这个本地键。
        var oldTransaction = string.IsNullOrWhiteSpace(order.ProviderTransactionId) ? "order" + order.Id : order.ProviderTransactionId;
        var oldKey = $"purchase:{order.PayChannel}:{oldTransaction}";
        await db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => row.IdempotencyKey == oldKey)
            .Where(row => row.OrderId == order.Id).ExecuteCommandAsync();
        if (shipped) db.Updateable<GameOrderEntity>().SetColumns(row => row.Status == OrderStatusEnum.Shipped).Where(row => row.Id == order.Id).ExecuteCommand();
        if (credited) db.Updateable<GameRoleEntity>().SetColumns(row => row.AllRecharge == 101).Where(row => row.Id == fixture.Role).ExecuteCommand();
        await Facts("reconstructed", FulfillmentStatusEnum.Failed, shipped, credited);
        // 还原旧结构后执行正式升级；同一库先核验缺证冻结，再导入双签证据。
        await db.Ado.ExecuteCommandAsync("ALTER TABLE game_order_fulfillment_entity DROP COLUMN dispatch_protocol, DROP COLUMN receiver_receipt, DROP COLUMN recharge_evidence, DROP COLUMN historical_credit, DROP COLUMN explicit_retry");
        var schema = new OwnershipMigrationSchema();
        schema.Prepare(db);
        schema.Prepare(db);
        await Facts("upgraded", FulfillmentStatusEnum.AwaitingConfirmation, shipped, credited);
        Assert.False((await fixture.Service.ShipAsync(order.Id, true)).IsSuccess);
        Assert.False((await fixture.Service.CompensateAsync(order.Id, "重复请求", 71)).IsSuccess);
        Assert.False((await fixture.Service.ReconcilePurchaseAsync(order.Id)).IsSuccess);
        await Facts("missing-receipt", FulfillmentStatusEnum.AwaitingConfirmation, shipped, credited);
        fixture.TrustReceipt = true;
        if (shipped)
        {
            Assert.False((await fixture.Service.ReconcilePurchaseAsync(order.Id)).IsSuccess);
            Assert.False((await fixture.Service.ShipAsync(order.Id, true)).IsSuccess);
            await Facts("need-local-proof", FulfillmentStatusEnum.GrantConfirmed, true, credited);
        }
        await fixture.ImportAsync(credited);
        Assert.True((await fixture.Service.ReconcilePurchaseAsync(order.Id)).IsSuccess);
        await Facts("reconciled", FulfillmentStatusEnum.Success, true, true);
        Assert.True((await fixture.Service.ShipAsync(order.Id, true)).IsSuccess);
        await Facts("replay", FulfillmentStatusEnum.Success, true, true);

        async Task Facts(string stage, FulfillmentStatusEnum status, bool delivered, bool localCredit)
        {
            var purchase = Assert.Single(await db.Queryable<GameOrderFulfillmentEntity>().ToListAsync());
            Assert.Equal(status, purchase.Status);
            Assert.Equal(oldKey, purchase.IdempotencyKey);
            Assert.Equal(delivered ? OrderStatusEnum.Shipped : OrderStatusEnum.NotShipped, (await db.Queryable<GameOrderEntity>().SingleAsync()).Status);
            Assert.Equal(localCredit ? 101 : 0, (await db.Queryable<GameRoleEntity>().SingleAsync()).AllRecharge);
            Assert.Equal(1, fixture.SendRequests);
            Assert.Single(fixture.Grants);
            Assert.Empty(fixture.Revokes);
            _output.WriteLine(JsonSerializer.Serialize(new { fault, stage, purchase = status.ToString(), refund = "none",
                shipped = delivered, recharge = localCredit ? 101 : 0, requestCount = fixture.SendRequests, actualGrantCount = fixture.Grants.Count, actualRevokeCount = fixture.Revokes.Count }));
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
        await using var fixture = await SettlementFixture.StartAsync();
        var order = fixture.Order;
        var key = $"purchase:{order.ApplicationId}:{order.Id}";
        using var sender = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        using var seed = await sender.PostAsJsonAsync(fixture.Url + "/game/api/req_player_send_item", new { OrderId = order.Id, IdempotencyKey = key });
        seed.EnsureSuccessStatusCode();
        await fixture.SeedLedgerAsync(confirmed ? FulfillmentStatusEnum.GrantConfirmed : FulfillmentStatusEnum.AwaitingConfirmation, "keyed");
        fixture.TrustReceipt = true;
        using var other = new SqlSugarClient(fixture.Db.CurrentConnectionConfig);
        var refund = new GameOrderShipService(other, new LoopbackFactory());
        await Observation("initial", null);
        if (sequence == "parallel")
        {
            var results = await Task.WhenAll(fixture.Service.ReconcilePurchaseAsync(order.Id), refund.RefundAsync(order.Id));
            Assert.Contains(results, result => result.IsSuccess);
            await Observation("parallel", string.Join(",", results.Select(item => item.IsSuccess)));
        }
        else if (sequence == "confirm-first")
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
        }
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

    [SkippableFact]
    public async Task ConfirmedPurchase_RefundSettlesOnceAfterNormalShipping()
    {
        await using var f = await SettlementFixture.StartAsync();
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

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_FinalNotGranted_ReusesKeyOnlyOnExplicitRetry(bool refundFirst)
    {
        await using var f = await SettlementFixture.StartAsync();
        await f.SeedLedgerAsync(FulfillmentStatusEnum.Pending, "keyed");
        Assert.False((await f.Service.ReconcilePurchaseAsync(f.Order.Id)).IsSuccess);
        if (refundFirst) Assert.False((await f.Service.RefundAsync(f.Order.Id)).IsSuccess);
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
        internal long Role => long.Parse(Order.RoleId);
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
                        SendRequests++; Grants.Add(key ?? "historical"); data = new { }; break;
                    case "req_player_refund_order":
                        RevokeRequests++; Assert.False(string.IsNullOrWhiteSpace(key)); Revokes.Add(key!); data = new { }; break;
                    case "query_player_send_item":
                        data = new { OrderId = TrustReceipt ? Order.Id : 0, IdempotencyKey = key, Order.ApplicationId, RoleId = Role, Order.Amount, ReceiptId = "synthetic-receipt", Granted = Grants.Contains(key ?? "historical"), Final = TrustReceipt }; break;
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
                RoleId = Order.RoleId, AreaId = Order.AreaId, AccountId = Order.AccountId, Amount = Order.Amount, PayChannel = "google",
                Type = FulfillmentTypeEnum.Purchase, Status = state, IdempotencyKey = $"purchase:{Order.ApplicationId}:{Order.Id}" };
            ReadServiceTestAuthorization.Insert(Db, row);
            await Db.Updateable<GameOrderFulfillmentEntity>().SetColumns(item => new GameOrderFulfillmentEntity
                { DispatchProtocol = protocol, ReceiverReceipt = null, RechargeEvidence = null }).Where(item => item.Id == row.Id).ExecuteCommandAsync();
        }

        internal async Task ImportAsync(bool credited)
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "u15-local-proof-" + Guid.NewGuid().ToString("N"))).FullName;
            var variables = new Dictionary<string, string?>();
            using var extractor = RSA.Create(2048);
            using var reviewer = RSA.Create(2048);
            try
            {
                var bytes = global::System.Text.Encoding.UTF8.GetBytes("synthetic database audit for order " + Order.Id);
                await File.WriteAllBytesAsync(Path.Combine(directory, "evidence.bin"), bytes);
                var digest = Convert.ToHexString(SHA256.HashData(bytes));
                var item = new PurchaseCreditEvidenceImport.Manifest(Order.ApplicationId, Order.Id, Role, 101, 7001, 7002, "audit", digest, credited);
                void Sign(PurchaseCreditEvidenceImport.Manifest entry)
                {
                    var raw = JsonSerializer.SerializeToUtf8Bytes(entry);
                    File.WriteAllBytes(Path.Combine(directory, "manifest.json"), raw);
                    Store("EXTRACTOR", extractor, 7001); Store("REVIEWER", reviewer, 7002);
                    void Store(string name, RSA rsa, long id)
                    {
                        var pem = Path.Combine(directory, name + ".pem");
                        File.WriteAllText(pem, rsa.ExportSubjectPublicKeyInfoPem());
                        File.WriteAllBytes(Path.Combine(directory, name.ToLowerInvariant() + ".sig"), rsa.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
                        Set("GFX_FULFILLMENT_EVIDENCE_" + name + "_PUBLIC_KEY", pem);
                        Set("GFX_FULFILLMENT_EVIDENCE_" + name + "_ID", id.ToString());
                    }
                }
                void Set(string name, string val)
                {
                    variables.TryAdd(name, Environment.GetEnvironmentVariable(name)); Environment.SetEnvironmentVariable(name, val);
                }
                void Import() => PurchaseCreditEvidenceImport.Run(Db, directory, Order.ApplicationId);
                Sign(item with { Amount = 999 });
                Assert.Throws<InvalidDataException>(Import);
                Sign(item);
                File.WriteAllBytes(Path.Combine(directory, "reviewer.sig"), new byte[256]);
                Assert.Throws<InvalidDataException>(Import);
                Assert.Null((await Db.Queryable<GameOrderFulfillmentEntity>().SingleAsync()).HistoricalCredit);
                Sign(item); Import(); Import();
                Assert.Single(await Db.Queryable<SystemLogOperationEntity>().ToListAsync());
            }
            finally
            {
                foreach (var pair in variables) Environment.SetEnvironmentVariable(pair.Key, pair.Value);
                Directory.Delete(directory, true);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _receiver.DisposeAsync(); Db.Dispose(); _pg.Dispose();
        }
    }
}
