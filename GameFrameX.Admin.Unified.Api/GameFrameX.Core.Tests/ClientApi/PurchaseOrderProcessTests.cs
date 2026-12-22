using GameFrameX.Core.Service.Business;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>真实 PostgreSQL、两个独立游戏服进程和同一 Mongo 存储的同单恢复演练。</summary>
public sealed class PurchaseOrderProcessTests
{
    [SkippableFact]
    public Task TwoNormalNodes_SettleOnce() => ExerciseAsync("normal", 0);

    [SkippableTheory]
    [InlineData("exit-after-claim", 43)]
    [InlineData("exit-before-receipt", 44)]
    [InlineData("exit-after-grant", 42)]
    public Task RollbackAndLostAck_SettleBothOrdersOnceAcrossGameProcesses(string fault, int exitCode) =>
        ExerciseAsync(fault, exitCode);

    private static async Task ExerciseAsync(string fault, int exitCode)
    {
        var host = Environment.GetEnvironmentVariable("GFX_U2_GAME_HOST");
        Skip.If(string.IsNullOrEmpty(host), "Run the isolated C42 process fixture");
        var mongoPort = int.Parse(Environment.GetEnvironmentVariable("GFX_U2_MONGO_PORT")!);
        var memberA = Environment.GetEnvironmentVariable("GFX_U2_MONGO_MEMBER")!;
        Assert.Matches("^u2-[0-9a-f]{12}-a$", memberA);
        var memberB = memberA[..^1] + "b";
        var portA = mongoPort;
        var portB = int.Parse(Environment.GetEnvironmentVariable("GFX_U2_MONGO_SECOND_PORT")!);
        async Task<bool> IsPrimaryAsync(string member)
        {
            using var probe = Process.Start(new ProcessStartInfo("docker") { ArgumentList =
                { "exec", member, "mongosh", "--quiet", "--eval", "quit(db.hello().isWritablePrimary ? 0 : 1)" }, UseShellExecute = false });
            await probe!.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            return probe.ExitCode == 0;
        }
        bool startsOnA = await IsPrimaryAsync(memberA);
        var primary = startsOnA ? memberA : memberB;
        var nextPrimary = startsOnA ? memberB : memberA;
        Assert.True(await IsPrimaryAsync(primary));
        mongoPort = startsOnA ? portA : portB;
        Assert.True(PostgresTestDatabase.TryCreate(out var pg, out var reason, "u2_process"), reason);
        using var postgres = pg!;
        using var db = new ClientApiTestDb(postgres);
        await PurchaseOrderTestContext.SeedAsync(db);
        db.SeedRole(3004, 1001, 2001, isSandbox: true);
        db.SeedPackage(7001, "process-fixture");
        db.InitBusinessTables(typeof(GamePurchaseOrderChannelTransactionEntity), typeof(GamePurchaseOrderFulfillmentEntity), typeof(GameOrderFulfillmentEntity));
        var catalog = await File.ReadAllTextAsync(Environment.GetEnvironmentVariable("GFX_U2_CATALOG")!);
        var version = JsonDocument.Parse(catalog).RootElement.GetProperty("catalogVersion").GetString()!;
        await new PurchaseOrderCatalogPublisher(db.MainDb).PublishAsync(db.TestApplication.Id, catalog);
        await db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>().SetColumns(p => p.CatalogVersion == version)
            .Where(p => p.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
        db.InitBusinessTables(typeof(GameLoginTicketKeyEntity));
        var ticketPolicy = FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 900);
        var ticketKeys = new GameLoginTicketKeyResolver(db.MainDb, ticketPolicy, ClientIdentityTestContext.Accessor(db));
        var issuer = new GameLoginTicketIssuer(ticketKeys, ticketPolicy);
        var loginTicket = await issuer.IssueAsync(new GameLoginTicketIssueContext(1001, 3001, 2001, "wss://fixture.invalid", db.TestApplication.Id, 7001));
        var secondTicket = await issuer.IssueAsync(new GameLoginTicketIssueContext(1001, 3004, 2001, "wss://fixture.invalid", db.TestApplication.Id, 7001));
        var verificationKey = Assert.Single(await ticketKeys.GetPublicKeysAsync());
        var keys = PurchaseOrderFulfillmentCryptography.CreateKeyPair();
        var run = Guid.NewGuid().ToString("N");
        var scope = db.TestApplication.Id + ":2001:sandbox";
        var options = new PurchaseOrderContractOptions { FulfillmentRetrySeconds = new[] { 1 } };
        options.FulfillmentTargets.Add(new PurchaseOrderFulfillmentTargetOptions { ApplicationId = db.TestApplication.Id, AreaId = 2001,
            Environment = "sandbox", Kid = "local", PrivateKeyPem = keys.PrivateKeyPem });
        var provider = new WeChatMiniGamePaymentPayloadProvider(new WeChatMiniGameDeliveryTests.StubOptionsProvider(
            WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id)), new WeChatMiniGameDeliveryTests.StubSessionStore("session-key", "openid-1"), new PurchaseOrderChannelBinding(db.MainDb));
        var controller = PurchaseOrderTestContext.CreateController(db, new[] { provider });
        // 真实 Client.Api 进程从数据库读取两个环境的加密版本，不能沿用内存桩的占位值。
        foreach (var config in await db.MainDb.Queryable<GamePaymentConfigEntity>().ToListAsync())
        {
            var wx = WeChatMiniGameDeliveryTests.Options(config.IsSandbox ? "sandbox" : "release", db.TestApplication.Id);
            var json = JsonSerializer.Serialize(wx);
            config.ConfigJson = PaymentConfigCrypto.EncryptConfigJson(config.PayChannel, json);
            Assert.True(SecretCrypto.IsEncrypted(config.ConfigJson));
            await db.MainDb.Updateable(config).ExecuteCommandAsync();
            var snapshot = await db.MainDb.Queryable<GamePaymentConfigVersionEntity>().SingleAsync(x => x.Id == config.CurrentVersionId);
            snapshot.ConfigJson = config.ConfigJson;
            snapshot.MerchantFingerprint = PaymentVersions.Fingerprint(config.PayChannel, json);
            await db.MainDb.Updateable(snapshot).ExecuteCommandAsync();
        }
        var orders = new List<GamePurchaseOrderEntity>();
        foreach (var sku in new[] { "100121", "100122" })
        {
            var offer = sku == "100121" ? "offer_AdvancedBattlePass" : "offer_AdvancedBattlePassAndLevels";
            var create = PurchaseOrderTestContext.Create(Guid.NewGuid().ToString(), sku, offer, catalogVersion: version, playerId: sku == "100121" ? "3001" : "3004", seasonId: "season-2026");
            var requestJson = JsonSerializer.Serialize(create);
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreatePurchaseOrderRequest>(requestJson.Replace("\"PlayerId\"", "\"roleId\"")));
            var id = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(create));
            Assert.Equal(create.PlayerId, db.MainDb.Ado.GetString(
                "select player_id from game_purchase_order_entity where public_order_id = @id", new { id }));
            Assert.Equal(0, db.MainDb.Ado.GetInt("select count(*) from information_schema.columns where table_schema = 'public' and table_name in ('game_purchase_order_entity','game_order_entity','game_purchase_order_page_snapshot_entity','game_order_fulfillment_entity') and column_name = 'role_id'"));
            Assert.Contains("player_id", db.MainDb.Ado.GetString("select indexdef from pg_indexes where indexname = 'idx_game_purchase_order_pending'"));
            Assert.Equal(id, PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(create)));
            orders.Add(await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(o => o.PublicOrderId == id));
            Assert.Equal("sandbox", orders.Last().Environment);
        }

        await db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>().SetColumns(p => p.IsContractEnabled == false)
            .Where(p => p.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
        var blocked = ClientApiResultReader.Read(await controller.CreateOrder(PurchaseOrderTestContext.Create(Guid.NewGuid().ToString(), catalogVersion: version)));
        Assert.NotEqual(0, blocked.GetProperty("code").GetInt32());
        Assert.True(await PurchaseOrderLegacyGuard.BlocksLegacyAsync(db.MainDb, db.TestApplication.Id));
        var recoveryPage = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.ListPendingOrders(
            new ListPendingPurchaseOrdersRequest { ProtocolVersion = "1", PlayerId = "3001", AreaId = "2001", PackageId = CommerceTestContext.PackageId })));
        Assert.Equal(new[] { orders[0].PublicOrderId }, recoveryPage.GetProperty("Items").EnumerateArray()
            .Select(item => item.GetProperty("OrderId").GetString()).Order());
        foreach (var order in orders)
        {
            var query = new QueryPurchaseOrderRequest { ProtocolVersion = "1", PlayerId = order.PlayerId, AreaId = "2001", OrderId = order.PublicOrderId, PackageId = CommerceTestContext.PackageId };
            var recovered = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.QueryOrder(query)));
            Assert.Equal(order.PublicOrderId, recovered.GetProperty("OrderId").GetString());
            Assert.Equal(order.PlayerId, recovered.GetProperty("PlayerId").GetString());
            Assert.False(recovered.TryGetProperty("roleId", out _));
            var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false, actualPrice: order.AmountMinor, transactionId: "wx-" + order.ProductId);
            for (int i = 0; i < 20; i++)
            {
                var reply = await WeChatMiniGameDeliveryTests.NotifyAsync(db, push.Body, push.Timestamp, push.Nonce, push.Signature);
                Assert.Equal(99999, reply.Payload.GetProperty("ErrCode").GetInt32());
            }
        }

        Assert.Equal(2, await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().CountAsync());
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false };
        using var http = new HttpClient(handler, false);
        var wire = new PurchaseOrderFulfillmentClient(new ClientApiTestHttpClientFactory(handler), options, TimeProvider.System);
        var dispatch = new PurchaseOrderFulfillmentDispatcher(db.MainDb, wire, options, TimeProvider.System);
        var processes = new List<Process>();
        var outgoingCounters = new List<string>();
        var evidence = Environment.GetEnvironmentVariable("GFX_U2_LEDGER_EVIDENCE");
        void Trace(string text)
        {
            if (!string.IsNullOrWhiteSpace(evidence))
                File.AppendAllText(Path.Combine(evidence, $"nodes-{fault}-{run}.log"), $"{DateTimeOffset.UtcNow:O} {text}{Environment.NewLine}");
        }

        Trace($"db={postgres.DatabaseName} mongo={mongoPort} run={run} catalog={version} initialNotifications=40 intents=2");
        async Task<string> StartAsync(string mode)
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.WorkingDirectory = Path.GetTempPath();
            start.Environment.Clear();
            start.Environment["TMPDIR"] = start.WorkingDirectory;
            start.Environment["HOME"] = start.WorkingDirectory;
            start.Environment["DOTNET_EnableDiagnostics"] = "0";
            var launcher = Environment.GetEnvironmentVariable("GFX_U2_ISOLATED_DOTNET");
            if (!string.IsNullOrEmpty(launcher)) start.FileName = launcher;
            foreach (var arg in new[] { host!, mongoPort.ToString(), run, mode }) start.ArgumentList.Add(arg);
            var counter = Path.Combine(Path.GetTempPath(), "u2-http-" + run + "-" + processes.Count);
            start.Environment["GFX_U2_GAME_HTTP_COUNTER"] = counter;
            start.Environment["GFX_U2_NONCE_RESULT"] = counter + ".claim";
            outgoingCounters.Add(counter);
            start.Environment["KC_FULFILL_TARGET"] = scope;
            start.Environment["KC_PURCHASE_LOGIN_PACKAGE"] = "7001";
            start.Environment["KC_LOGIN_TICKET_PUBLIC_KEYS"] = JsonSerializer.Serialize(new Dictionary<string,string> { [verificationKey.Kid] = verificationKey.PublicKeyPem });
            start.Environment["KC_FULFILL_PUBLIC_KEYS"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["local"] = keys.PublicKeyPem });
            var process = Process.Start(start)!;
            processes.Add(process);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            while (await process.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (!line.StartsWith("READY ", StringComparison.Ordinal)) continue;
                var origin = new Uri(line.Substring(6));
                Assert.True(origin.IsLoopback);
                Trace($"pid={process.Id} mode={mode} ready={origin.Authority}");
                return origin.GetLeftPart(UriPartial.Authority);
            }
            await process.WaitForExitAsync(timeout.Token);
            var error = await process.StandardError.ReadToEndAsync();
            throw new InvalidOperationException("Game process exited before ready: " + process.ExitCode + " " + error);

        }
        async Task RouteAsync(string url) => await db.MainDb.Updateable<GameAreaEntity>().SetColumns(area => area.HttpManageUrl == url)
            .Where(area => area.Id == 2001).ExecuteCommandAsync();

        try
        {
            var crash = await StartAsync(fault);
            var survivor = await StartAsync("normal");
            Assert.NotEqual(crash, survivor);
            using var bind = await http.PostAsJsonAsync(survivor + "/fixture/bind", new { ticket = loginTicket.Ticket });
            bind.EnsureSuccessStatusCode();
            Assert.Equal("", await bind.Content.ReadFromJsonAsync<string>());
            using var boundAgain = await http.PostAsJsonAsync(crash + "/fixture/bind", new { ticket = loginTicket.Ticket });
            Assert.Equal("", await boundAgain.Content.ReadFromJsonAsync<string>());
            using var bindSecond = await http.PostAsJsonAsync(survivor + "/fixture/bind", new { userId = 18, ticket = secondTicket.Ticket });
            Assert.Equal("", await bindSecond.Content.ReadFromJsonAsync<string>());
            var restarted = crash;
            if (fault != "normal")
            {
                await RouteAsync(crash);
                Assert.Equal(1, await dispatch.DispatchDueAsync("before-crash", 1));
                await processes[0].WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
                Assert.Equal(exitCode, processes[0].ExitCode);
                Trace($"pid={processes[0].Id} exit={processes[0].ExitCode}");
                Assert.Equal(0, await db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
                using (var stop = Process.Start(new ProcessStartInfo("docker") { ArgumentList = { "stop", primary }, UseShellExecute = false }))
                {
                    await stop!.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
                    Assert.Equal(0, stop.ExitCode);
                }
                try
                {
                    using var election = new CancellationTokenSource(TimeSpan.FromSeconds(50));
                    while (!await IsPrimaryAsync(nextPrimary)) await Task.Delay(250, election.Token);
                }
                finally
                {
                    using var restart = Process.Start(new ProcessStartInfo("docker") { ArgumentList = { "start", primary }, UseShellExecute = false });
                    await restart!.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
                    Assert.Equal(0, restart.ExitCode);
                }
                mongoPort = startsOnA ? portB : portA;
                survivor = await StartAsync("normal");
                restarted = await StartAsync("normal");
                Trace($"elected={nextPrimary} port={mongoPort}");
            }
            Assert.NotEqual(survivor, restarted);
            await RouteAsync(restarted);
            var order = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(o => o.Id == orders[1].Id);
            var intent = await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().SingleAsync(o => o.PurchaseOrderId == order.Id);
            var digest = (await db.MainDb.Queryable<GameOrderCatalogEntity>().SingleAsync(c => c.CatalogVersion == version)).Digest;
            var calls = Enumerable.Range(0, 20).Select(i => wire.SendFulfillAsync(order, intent, digest, i % 2 == 0 ? survivor : restarted, default)).ToArray();
            using var rewrite = await http.PostAsync(survivor + "/fixture/rewrite", null);
            rewrite.EnsureSuccessStatusCode();
            var delivered = await Task.WhenAll(calls);
            Assert.All(delivered, r => Assert.Contains(r.Ack!.Code, new[] { 0, 1, 2 }));
            Assert.Single(delivered.Where(r => r.Ack!.Granted == true).Select(r => r.Ack!.ReceiptId).Distinct());
            await Task.Delay(1200);
            await dispatch.DispatchDueAsync("after-restart");
            Assert.Equal(2, await db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(2, await db.MainDb.Queryable<GamePurchaseOrderEntity>().CountAsync(o => o.DeliveryState == PurchaseOrderDeliveryState.Settled));
            foreach (var confirmed in orders)
            {
                var repeated = WeChatMiniGameDeliveryTests.BuildDeliveryPush(confirmed, false, false, actualPrice: confirmed.AmountMinor, transactionId: "wx-" + confirmed.ProductId);
                var ack = await WeChatMiniGameDeliveryTests.NotifyAsync(db, repeated.Body, repeated.Timestamp, repeated.Nonce, repeated.Signature);
                Assert.Equal(0, ack.Payload.GetProperty("ErrCode").GetInt32());
            }
            var state = await http.GetFromJsonAsync<JsonElement>(survivor + "/fixture/state");
            var secondState = await http.GetFromJsonAsync<JsonElement>(survivor + "/fixture/state?userId=18");
            Assert.Equal(1, state.GetProperty("revision").GetInt64());
            Assert.Equal(1, secondState.GetProperty("revision").GetInt64());
            Assert.Equal(1, state.GetProperty("receipts").GetArrayLength());
            Assert.Equal(1, secondState.GetProperty("receipts").GetArrayLength());
            Assert.Equal("2", state.GetProperty("save").GetProperty("progress").GetString());
            var entries = state.GetProperty("entries").EnumerateArray().Concat(secondState.GetProperty("entries").EnumerateArray()).OrderBy(e => e.GetProperty("productId").GetString()).ToArray();
            Assert.Equal(new[] { "3001", "3004" }, entries.Select(e => e.GetProperty("playerId").GetString()));
            Assert.All(entries, e => Assert.False(e.TryGetProperty("roleId", out _)));
            Assert.Equal(new[] { 0, 7 }, entries.Select(e => e.GetProperty("grant").GetProperty("extraLevels").GetInt32()));
            Assert.All(entries, e => Assert.Equal("season-2026", e.GetProperty("seasonId").GetString()));
            Assert.All(entries, e => Assert.Equal("normal", e.GetProperty("grant").GetProperty("battlepassTypeId").GetString()));

            Trace("two roles settled, one receipt each, replay notifications acknowledged, concurrent requests=20");
            var catalogItems = JsonDocument.Parse(catalog).RootElement.GetProperty("items").EnumerateArray();
            var currency = catalogItems.First(item => item.GetProperty("productType").GetString() == "currency" && item.GetProperty("status").GetString() == "onSale");
            await db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>().SetColumns(p => p.IsContractEnabled == true).Where(p => p.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
            var currencyIntent = PurchaseOrderTestContext.Create(Guid.NewGuid().ToString(), currency.GetProperty("productId").GetString()!,
                currency.GetProperty("offerKey").GetString()!, catalogVersion: version, seasonId: null);
            var thirdId = PurchaseOrderTestContext.OrderIdOf(await controller.CreateOrder(currencyIntent));
            var third = await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(o => o.PublicOrderId == thirdId);
            await db.MainDb.Updateable<GamePurchaseOrderPolicyEntity>().SetColumns(p => p.IsContractEnabled == false).Where(p => p.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
            await RouteAsync("http://127.0.0.1:1");
            await PurchaseOrderCallbackProcess.ConfirmAsync(postgres, third, keys.PrivateKeyPem, http, stopAfterPayment: true);
            Assert.Equal(PurchaseOrderPaymentState.Paid, (await db.MainDb.Queryable<GamePurchaseOrderEntity>().SingleAsync(o => o.Id == third.Id)).PaymentState);
            Assert.Equal(2, await db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
            await RouteAsync(restarted);
            await PurchaseOrderCallbackProcess.ConfirmAsync(postgres, third, keys.PrivateKeyPem, http);
            Assert.Equal(3, await db.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
            var final = await http.GetFromJsonAsync<JsonElement>(survivor + "/fixture/state");
            Assert.Equal(2, final.GetProperty("revision").GetInt64());
            Assert.Equal(2, final.GetProperty("receipts").GetArrayLength());
            var credit = final.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("productType").GetString() == "currency").GetProperty("grant");
            string currencyId = credit.GetProperty("currencyId").GetString()!;
            int quantity = credit.GetProperty("amount").GetInt32();
            Assert.True(quantity > 0);
            var operation = Guid.NewGuid().ToString("N");
            async Task<string?> SpendAsync(string server, string requestId, int journal, long revision)
            {
                using var response = await http.PostAsJsonAsync(server + "/fixture/spend", new
                {
                    Revision = revision, Journal = journal, Ordinal = 1, RequestId = requestId, Amounts = new Dictionary<string,int> { [currencyId] = quantity }
                }, new JsonSerializerOptions { PropertyNamingPolicy = null });
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<string>();
            }
            var concurrent = Enumerable.Range(0, 20).Select(i => SpendAsync(i % 2 == 0 ? restarted : survivor, operation, 10, 2)).ToArray();
            using var oldDevice = await http.PostAsync(survivor + "/fixture/rewrite", null);
            oldDevice.EnsureSuccessStatusCode();
            var debits = await Task.WhenAll(concurrent);
            Assert.All(debits, item => Assert.Equal("Unavailable", item));
            Assert.Equal("Unavailable", await SpendAsync(restarted, operation, 10, 2));
            Assert.Equal("Unavailable", await SpendAsync(survivor, Guid.NewGuid().ToString("N"), 10, 2));
            var afterSpend = await http.GetFromJsonAsync<JsonElement>(survivor + "/fixture/state");
            Assert.Equal(2, afterSpend.GetProperty("revision").GetInt64());
            Assert.Equal(2, afterSpend.GetProperty("receipts").GetArrayLength());
            Assert.Equal("2", afterSpend.GetProperty("save").GetProperty("progress").GetString());
            Assert.DoesNotContain(afterSpend.GetProperty("entries").EnumerateArray(), e => e.GetProperty("productType").GetString() == "currencySpend");
            var retainedCredit = afterSpend.GetProperty("entries").EnumerateArray()
                .Single(e => e.GetProperty("productType").GetString() == "currency").GetProperty("grant");
            Assert.Equal(quantity, retainedCredit.GetProperty("amount").GetInt32());
            var gameHttpRequests = outgoingCounters.Select(path => int.Parse(File.ReadAllText(path))).ToArray();
            Assert.All(gameHttpRequests, count => Assert.Equal(0, count));
            var sharedNonceWinners = outgoingCounters.Sum(path => int.Parse(File.ReadAllText(path + ".claim")));
            Assert.Equal(1, sharedNonceWinners);
            if (!string.IsNullOrWhiteSpace(evidence))
            {
                var direct = await db.MainDb.Queryable<GamePurchaseOrderEntity>().OrderBy(row => row.Id).ToListAsync();
                var transactions = await db.MainDb.Queryable<GamePurchaseOrderChannelTransactionEntity>().ToListAsync();
                var intents = await db.MainDb.Queryable<GamePurchaseOrderFulfillmentEntity>().ToListAsync();
                var receipts = afterSpend.GetProperty("receipts").EnumerateArray().Concat(secondState.GetProperty("receipts").EnumerateArray()).ToList();
                var matched = direct.Select(row =>
                {
                    var payment = Assert.Single(transactions, tx => tx.PurchaseOrderId == row.Id);
                    var sent = Assert.Single(intents, item => item.PurchaseOrderId == row.Id);
                    var receipt = Assert.Single(receipts, item => item.GetProperty("publicOrderId").GetString() == row.PublicOrderId);
                    Assert.Equal(row.ProviderTransactionId, payment.ProviderTransactionId);
                    Assert.Equal(row.ReceiptId, receipt.GetProperty("receiptId").GetString());
                    Assert.Equal(PurchaseOrderDeliveryState.Settled, sent.State);
                    Assert.Equal(row.FulfillmentKey, sent.FulfillmentKey);
                    return new { row.ProductId, row.PlayerId, row.PublicOrderId, row.AmountMinor, row.Currency, row.ReceiptId, row.DeliveryState,
                        row.EntitlementRevision, payment.Result, payment.ProviderTransactionId, sent.FulfillmentKey, row.SeasonId };
                }).ToArray();
                Assert.Equal(3, matched.Length);
                var sample = new { matched, gameHttpRequests, sharedNonceWinners, app = db.TestApplication.Id.ToString(), env = "sandbox", expectedCurrency = currencyId, revision = 2, otherRole = secondState.GetProperty("entries"),
                    entries = afterSpend.GetProperty("entries"), receipts = afterSpend.GetProperty("receipts").GetArrayLength(), secondRoleReceipts = secondState.GetProperty("receipts").GetArrayLength() };
                await File.WriteAllTextAsync(Path.Combine(evidence, "ledger-" + fault + "-" + run + ".json"), JsonSerializer.Serialize(sample));
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                if (!process.HasExited) process.Kill(true);
                await process.WaitForExitAsync();
                Trace($"pid={process.Id} stopped={process.HasExited}");
                process.Dispose();
            }
            foreach (var counter in outgoingCounters)
            {
                File.Delete(counter);
                File.Delete(counter + ".claim");
            }
        }
    }
}
