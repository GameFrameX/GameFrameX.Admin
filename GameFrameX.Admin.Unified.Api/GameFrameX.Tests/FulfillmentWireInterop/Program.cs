using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;

// 履约线协议本机联调客户端（gfx-doc C58 wire-harness.md「Admin 客户端契约」）。
// 用真实 FulfillmentClient（v2 HMAC 签名）与真实 FulfillmentVerdictRules.Classify 走完 9 步场景；
// `--self-check` 用内存模拟宿主跑同一套场景与断言，不访问网络。
const string DefaultCatalogPath = "/Users/blank/Documents/UnityWorks/A/jizhanluoma/gfx-doc/dev/payment-order/changes/C58-unified-fulfillment-wire/catalog/purchase-catalog.json";

if (args.Contains("--self-check"))
{
    return SelfCheck();
}

return await RunInteropAsync();

static async Task<int> RunInteropAsync()
{
    var url = Environment.GetEnvironmentVariable("GFX_GAME_WIRE_URL");
    var secret = Environment.GetEnvironmentVariable("GFX_GAME_WIRE_SECRET");
    if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(secret))
    {
        var missing = new[] { "GFX_GAME_WIRE_URL", "GFX_GAME_WIRE_SECRET" }.Where(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)));
        Console.Error.WriteLine("missing required environment variable(s): " + string.Join(", ", missing));
        return 2;
    }

    try
    {
        var target = WireTarget.Parse(Environment.GetEnvironmentVariable("GFX_GAME_WIRE_TARGET"));
        var gem2 = CatalogReader.ReadOnSale(CatalogPath(), "100004");
        var goodClient = new FulfillmentClient(new SingleHttpClientFactory(), new FulfillmentOptions { HttpSignSecret = secret });
        var badClient = new FulfillmentClient(new SingleHttpClientFactory(), new FulfillmentOptions { HttpSignSecret = secret + "-wrong" });
        var host = new RealWireHost(url, goodClient, badClient);
        return await Scenario.RunAsync(host, target, gem2, Console.Out.WriteLine);
    }
    catch (ScenarioFailure failure)
    {
        Console.Error.WriteLine("SETUP FAIL " + failure.Message);
        return 1;
    }
}

static int SelfCheck()
{
    try
    {
        var gem2 = CatalogReader.ReadOnSale(CatalogPath(), "100004");
        var target = WireTarget.Parse("12001:901:sandbox");
        CheckConstruction(target, gem2);
        var host = new SimulatedWireHost();
        return Scenario.RunAsync(host, target, gem2, Console.Out.WriteLine).GetAwaiter().GetResult();
    }
    catch (ScenarioFailure failure)
    {
        Console.Error.WriteLine("SETUP FAIL " + failure.Message);
        return 1;
    }
}

static string CatalogPath() => Environment.GetEnvironmentVariable("GFX_GAME_WIRE_CATALOG") is { Length: > 0 } path ? path : DefaultCatalogPath;

/// <summary>自检第一步：证明请求构造与 harness 约定一致（幂等键、目标、空明细摘要、目录金额）。</summary>
static void CheckConstruction(WireTarget target, CatalogProduct gem2)
{
    var bodies = new WireBodies(target);
    var digest = WireBodies.EmptyItemsDigest;
    Check.That(digest.Length == 64 && digest.All(Uri.IsHexDigit) && digest == digest.ToLowerInvariant(), "digest must be 64 lowercase hex");
    Check.Equal(FulfillmentItems.DigestOf(new List<PropertyItemResponse>()), digest, "digest equals DigestOf(empty items)");
    Check.Equal("purchase:12001:PO-X", WireBodies.PurchaseKey("PO-X"), "purchase key format");
    var grant = bodies.Grant("PO-X", 100004, gem2.AmountMinor, gem2.GrantSpec, "interop");
    Check.Equal(12001L, grant.ApplicationId, "ApplicationId");
    Check.Equal(901L, grant.AreaId, "AreaId");
    Check.Equal(true, grant.IsSandbox, "IsSandbox");
    Check.Equal(0, grant.Items.Count, "Items must be empty for typed grants");
    Check.Equal(digest, grant.GrantDigest, "GrantDigest");
    Check.Equal(3000u, grant.Amount, "100004 amount from catalog");
    Check.Equal(JsonNode.Parse(gem2.GrantSpec)!.ToJsonString(), JsonNode.Parse(grant.GrantSpec)!.ToJsonString(), "GrantSpec from catalog");
    Check.Equal("refund:12001:PO-X", bodies.Refund("PO-X", 100003, 600, WireBodies.GemCurrencyGrantSpec).IdempotencyKey, "refund key format");
    Check.Equal(new WireTarget(7, 8, false), WireTarget.Parse("7:8:release"), "target parsing");
    Console.Out.WriteLine("STEP 0 OK request construction");
}

internal sealed class ScenarioFailure : Exception
{
    public ScenarioFailure(string message) : base(message) { }
}

internal static class Check
{
    public static void That(bool condition, string message)
    {
        if (!condition) { throw new ScenarioFailure(message); }
    }

    public static void Equal<T>(T expected, T actual, string name)
    {
        if (!Equals(expected, actual)) { throw new ScenarioFailure($"{name}: expected {expected}, got {actual}"); }
    }
}

/// <summary>GFX_GAME_WIRE_TARGET `app:area:env`。</summary>
internal sealed record WireTarget(long ApplicationId, long AreaId, bool IsSandbox)
{
    public static WireTarget Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { return new WireTarget(12001, 901, true); }

        var parts = text.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[0], out var applicationId) || !long.TryParse(parts[1], out var areaId)
            || parts[2] is not ("sandbox" or "release"))
        {
            throw new ScenarioFailure($"GFX_GAME_WIRE_TARGET must look like app:area:env (e.g. 12001:901:sandbox), got '{text}'");
        }

        return new WireTarget(applicationId, areaId, parts[2] == "sandbox");
    }
}

internal sealed record CatalogProduct(long AmountMinor, string GrantSpec);

internal static class CatalogReader
{
    /// <summary>读取 v4 目录中指定 productId 的在售条目；GrantSpec 为该对象的原始 JSON 文本。</summary>
    public static CatalogProduct ReadOnSale(string path, string productId)
    {
        JsonObject? catalog;
        try
        {
            catalog = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new ScenarioFailure($"cannot read catalog '{path}': {exception.Message}");
        }

        var items = catalog?["items"] as JsonArray ?? throw new ScenarioFailure($"catalog '{path}' has no items array");
        JsonObject? matched = null;
        foreach (var node in items)
        {
            if (node is JsonObject item && item["productId"]?.GetValue<string>() == productId)
            {
                matched = item;
                break;
            }
        }

        if (matched == null || matched["status"]?.GetValue<string>() != "onSale")
        {
            throw new ScenarioFailure($"catalog '{path}' has no onSale item with productId {productId}");
        }

        return new CatalogProduct(matched["amountMinor"]!.GetValue<long>(), matched["grantSpec"]!.ToJsonString());
    }
}

/// <summary>场景使用的三个线协议请求的构造与分类；联调与自检共用。</summary>
internal sealed class WireBodies
{
    public const string Channel = "wechatminigame";
    public const string Platform = "android";
    public const string AccountId = "1001";
    public const long PlayerId = 2001;
    public const string GemCurrencyGrantSpec = "{\"currencyAmount\":160,\"currencyId\":\"Gem\",\"grantKind\":\"typed\",\"rewardType\":\"offerCurrency\"}";
    public const string BattlePassGrantSpec = "{\"battlepassTypeId\":\"normal\",\"extraLevels\":0,\"grantKind\":\"typed\",\"rewardId\":\"offer_AdvancedBattlePass\",\"rewardType\":\"offerPremiumBattlepass\",\"tier\":\"advanced\"}";
    public const long PaidAt = 1766966400;

    private readonly WireTarget _target;

    public WireBodies(WireTarget target) { _target = target; }

    /// <summary>空道具明细的意图摘要：sha256("[]")，小写十六进制。</summary>
    public static string EmptyItemsDigest => FulfillmentItems.Sha256Hex("[]");

    public static string WrongDigest => FulfillmentItems.Sha256Hex("[1]");

    public static string PurchaseKey(string orderId) => $"purchase:12001:{orderId}";

    public static string RefundKey(string orderId) => $"refund:12001:{orderId}";

    public PlayerSendItemRequest Grant(string orderId, long productId, long amountMinor, string grantSpec, string transactionReference, string? digest = null) => new()
    {
        IdempotencyKey = PurchaseKey(orderId),
        ApplicationId = _target.ApplicationId,
        AreaId = _target.AreaId,
        AccountId = AccountId,
        PlayerId = PlayerId,
        IsRecharge = true,
        OrderId = orderId,
        ProductId = productId,
        Items = new List<PropertyItemResponse>(),
        GrantDigest = digest ?? EmptyItemsDigest,
        Amount = (uint)amountMinor,
        Channel = Channel,
        PayChannel = Channel,
        Platform = Platform,
        IsSandbox = _target.IsSandbox,
        GrantSpec = grantSpec,
        PaidAt = PaidAt,
        TransactionReference = transactionReference,
    };

    public PlayerSendItemQueryRequest Query(string orderId, string? digest = null) => new()
    {
        IdempotencyKey = PurchaseKey(orderId),
        OrderId = orderId,
        PlayerId = PlayerId,
        GrantDigest = digest ?? EmptyItemsDigest,
    };

    public PlayerRefundOrderRequest Refund(string orderId, long productId, long amountMinor, string grantSpec) => new()
    {
        IdempotencyKey = RefundKey(orderId),
        ApplicationId = _target.ApplicationId,
        AreaId = _target.AreaId,
        AccountId = AccountId,
        RoleId = PlayerId,
        IsRecharge = true,
        ProductId = productId,
        OrderId = orderId,
        Items = new List<PropertyItemResponse>(),
        GrantDigest = EmptyItemsDigest,
        Amount = (uint)amountMinor,
        Channel = Channel,
        PayChannel = Channel,
        Platform = Platform,
        IsSandbox = _target.IsSandbox,
        Reason = "interop",
    };

    public static FulfillmentVerdict Classify(FulfillmentResponse response, string idempotencyKey, string orderId, FulfillmentOperation operation, string expectedDigest)
    {
        return FulfillmentVerdictRules.Classify(response,
            new GameOrderFulfillmentEntity { IdempotencyKey = idempotencyKey },
            new GameOrderEntity { OrderId = orderId }, operation, expectedDigest);
    }
}

/// <summary>场景只依赖这组能力：真实实现走网络，自检实现在内存中按宿主契约模拟。</summary>
internal interface IWireHost
{
    Task<FulfillmentResponse> GrantAsync(PlayerSendItemRequest request, bool wrongSecret = false);

    Task<FulfillmentResponse> QueryAsync(PlayerSendItemQueryRequest request);

    Task<FulfillmentResponse> RevokeAsync(PlayerRefundOrderRequest request);

    Task<JsonObject> FixtureStateAsync(string orderId);
}

internal static class Scenario
{
    private const int PayloadMismatchCode = 4110;

    public static async Task<int> RunAsync(IWireHost host, WireTarget target, CatalogProduct gem2, Action<string> log)
    {
        var bodies = new WireBodies(target);
        string order1 = "PO-INTEROP-1", order2 = "PO-INTEROP-2", orderPass = "PO-INTEROP-3", order3 = "PO-INTEROP-4";
        string? receiptId1 = null;
        long? committedAt1 = null;

        var steps = new (string Name, Func<Task<string>> Run)[]
        {
            ("grant 100003", async () =>
            {
                var digest = WireBodies.EmptyItemsDigest;
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(request.IdempotencyKey, receipt!.IdempotencyKey, "IdempotencyKey echo");
                Check.Equal(order1, receipt.OrderId, "OrderId echo");
                Check.Equal(digest, receipt.GrantDigest, "GrantDigest echo");
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, digest), "Classify(Grant)");
                receiptId1 = receipt.ReceiptId;
                committedAt1 = receipt.CommittedAt;
                return $"receiptId={receipt.ReceiptId} committedAt={receipt.CommittedAt}";
            }),
            ("replay same key", async () =>
            {
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1");
                var response = await host.GrantAsync(request);
                var receipt = response.Receipt;
                Check.That(receipt != null, Describe("receipt", response));
                Check.Equal(receiptId1, receipt!.ReceiptId, "ReceiptId on replay");
                Check.Equal(committedAt1, receipt.CommittedAt, "CommittedAt on replay");
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                return $"same receiptId={receipt.ReceiptId}";
            }),
            ("grant with wrong digest", async () =>
            {
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1", WireBodies.WrongDigest);
                var response = await host.GrantAsync(request);
                Check.That(response.TransportSucceeded, Describe("transport", response));
                Check.Equal((int?)PayloadMismatchCode, response.BusinessCode, "BusinessCode");
                Check.Equal("payload-mismatch", response.Message, "Message");
                Check.That(response.Receipt == null, "Receipt must be null on business failure");
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                return $"code={response.BusinessCode} message={response.Message}";
            }),
            ("query", async () =>
            {
                var request = bodies.Query(order1);
                var response = await host.QueryAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Query, request.GrantDigest), "Classify(Query)");
                var wrong = bodies.Query(order1, WireBodies.WrongDigest);
                var mismatch = await host.QueryAsync(wrong);
                Check.That(mismatch.TransportSucceeded, Describe("transport", mismatch));
                Check.Equal((int?)PayloadMismatchCode, mismatch.BusinessCode, "BusinessCode");
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(mismatch, wrong.IdempotencyKey, order1, FulfillmentOperation.Query, wrong.GrantDigest), "Classify(Query)");
                return $"granted/final; wrong digest code={mismatch.BusinessCode}";
            }),
            ("grant 100004 from catalog", async () =>
            {
                var request = bodies.Grant(order2, 100004, gem2.AmountMinor, gem2.GrantSpec, "interop-2");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order2, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                foreach (var orderId in new[] { order1, order2 })
                {
                    var state = await host.FixtureStateAsync(orderId);
                    Check.Equal("granted", state["status"]?.GetValue<string>(), $"fixture status {orderId}");
                    var entries = state["entries"] as JsonArray;
                    Check.That(entries != null, $"fixture entries {orderId}");
                    var currency = entries!.Where(entry => entry?["productType"]?.GetValue<string>() == "currency").ToList();
                    Check.Equal(1, entries!.Count, $"fixture entry count {orderId}");
                    Check.Equal(1, currency.Count, $"fixture currency entry count {orderId}");
                }

                return $"amount={gem2.AmountMinor} receiptId={receipt!.ReceiptId}";
            }),
            ("grant battlepass 100121", async () =>
            {
                var request = bodies.Grant(orderPass, 100121, 12800, WireBodies.BattlePassGrantSpec, "interop-3");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && !receipt.Granted && receipt.Final, Describe("final not-granted receipt", response));
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, orderPass, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                var state = await host.FixtureStateAsync(orderPass);
                Check.Equal("review", state["status"]?.GetValue<string>(), "fixture status");
                Check.Equal(0, (state["entries"] as JsonArray)?.Count ?? 0, "fixture entries");
                return $"receiptId={receipt!.ReceiptId} message={response.Message}";
            }),
            ("refund first order", async () =>
            {
                var request = bodies.Refund(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec);
                var response = await host.RevokeAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && !receipt.Granted && receipt.Final, Describe("final not-granted receipt", response));
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Revoke, request.GrantDigest), "Classify(Revoke)");
                var state = await host.FixtureStateAsync(order1);
                Check.Equal(1800000900L, state["refundRequestedAt"]?.GetValue<long>(), "fixture refundRequestedAt");
                return $"receiptId={receipt!.ReceiptId} message={response.Message}";
            }),
            ("wrong secret", async () =>
            {
                var request = bodies.Grant(order3, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-4");
                var response = await host.GrantAsync(request, wrongSecret: true);
                Check.That(response.Error?.StartsWith("transport:", StringComparison.Ordinal) == true, Describe("Error starting with transport:", response));
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(response, request.IdempotencyKey, order3, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                var state = await host.FixtureStateAsync(order3);
                Check.Equal("missing", state["status"]?.GetValue<string>(), "fixture status");
                return $"error={response.Error}";
            }),
            ("query unknown key", async () =>
            {
                var request = bodies.Query("PO-INTEROP-NONE");
                var response = await host.QueryAsync(request);
                Check.That(response.TransportSucceeded, Describe("transport", response));
                Check.Equal((int?)0, response.BusinessCode, "BusinessCode");
                // 未落定：granted:false/final:false 回执或空回执都视为 Retry。
                Check.That(response.Receipt == null || !response.Receipt.Final, "Receipt must be absent or not final");
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(response, request.IdempotencyKey, request.OrderId, FulfillmentOperation.Query, request.GrantDigest), "Classify(Query)");
                return response.Receipt == null ? "receipt=null" : "receipt not final";
            }),
        };

        for (var index = 0; index < steps.Length; index++)
        {
            var number = index + 1;
            try
            {
                var detail = await steps[index].Run();
                log($"STEP {number} OK {steps[index].Name}: {detail}");
            }
            catch (ScenarioFailure failure)
            {
                log($"STEP {number} FAIL {failure.Message}");
                return 1;
            }
            catch (Exception exception) when (exception is not ScenarioFailure)
            {
                log($"STEP {number} FAIL {exception.GetType().Name}: {exception.Message}");
                return 1;
            }
        }

        log("INTEROP OK");
        return 0;
    }

    private static PlayerSendItemReceiptResponse? RequireTransport(FulfillmentResponse response)
    {
        Check.That(response.TransportSucceeded, Describe("transport success", response));
        return response.Receipt;
    }

    private static string Describe(string expectation, FulfillmentResponse response) =>
        $"expected {expectation}; got transport={response.TransportSucceeded} code={response.BusinessCode} message='{response.Message}' error='{response.Error}'" +
        (response.Receipt == null ? " receipt=null"
            : $" receipt(granted={response.Receipt.Granted} final={response.Receipt.Final} id={response.Receipt.ReceiptId} committedAt={response.Receipt.CommittedAt} key={response.Receipt.IdempotencyKey} order={response.Receipt.OrderId} digest={response.Receipt.GrantDigest})");
}

internal sealed class SingleHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}

internal sealed class RealWireHost : IWireHost
{
    private readonly FulfillmentClient _good;
    private readonly FulfillmentClient _bad;
    private readonly HttpClient _fixture = new();

    public RealWireHost(string url, FulfillmentClient good, FulfillmentClient bad)
    {
        _good = good;
        _bad = bad;
        Area = new GameAreaEntity { HttpManageUrl = url.TrimEnd('/'), FulfillmentApiPrefix = "game/api" };
    }

    private GameAreaEntity Area { get; }

    public Task<FulfillmentResponse> GrantAsync(PlayerSendItemRequest request, bool wrongSecret = false) =>
        (wrongSecret ? _bad : _good).GrantAsync(Area, request, CancellationToken.None);

    public Task<FulfillmentResponse> QueryAsync(PlayerSendItemQueryRequest request) => _good.QueryAsync(Area, request, CancellationToken.None);

    public Task<FulfillmentResponse> RevokeAsync(PlayerRefundOrderRequest request) => _good.RevokeAsync(Area, request, CancellationToken.None);

    public async Task<JsonObject> FixtureStateAsync(string orderId)
    {
        using var response = await _fixture.GetAsync($"{Area.HttpManageUrl}/fixture/state?orderId={Uri.EscapeDataString(orderId)}");
        var body = await response.Content.ReadAsStringAsync();
        Check.That(response.IsSuccessStatusCode, $"fixture state {orderId}: HTTP {(int)response.StatusCode} {body}");
        return JsonNode.Parse(body) as JsonObject ?? throw new ScenarioFailure($"fixture state {orderId}: not a JSON object");
    }
}

/// <summary>自检用内存宿主：按 fulfillment-wire.md 第 4/5 节模拟账本应答，不验签、不访问网络。</summary>
internal sealed class SimulatedWireHost : IWireHost
{
    private const long Clock = 1800000900;

    private sealed record Entry(PlayerSendItemRequest Request, bool Granted, long CommittedAt, string ReceiptId);

    private readonly Dictionary<string, Entry> _ledger = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refunded = new(StringComparer.Ordinal);
    private int _receiptSequence;

    public Task<FulfillmentResponse> GrantAsync(PlayerSendItemRequest request, bool wrongSecret = false)
    {
        if (wrongSecret)
        {
            // 真实宿主对错误签名答 401，FulfillmentClient 把它归为传输失败。
            return Task.FromResult(new FulfillmentResponse { Error = "transport:HttpRequestException" });
        }

        if (_ledger.TryGetValue(request.IdempotencyKey, out var existing))
        {
            return Task.FromResult(SamePayload(existing.Request, request)
                ? Receipt(existing, existing.Granted, request)
                : Business(4110, "payload-mismatch"));
        }

        // 战令没有赛季上下文 → season-missing → 账本 review，终局未授予。
        var granted = request.ProductId != 100121;
        var entry = new Entry(request, granted, Clock, $"receipt-{++_receiptSequence}");
        _ledger[request.IdempotencyKey] = entry;
        return Task.FromResult(Receipt(entry, granted, request));
    }

    public Task<FulfillmentResponse> QueryAsync(PlayerSendItemQueryRequest request)
    {
        if (!_ledger.TryGetValue(request.IdempotencyKey, out var entry))
        {
            return Task.FromResult(new FulfillmentResponse { TransportSucceeded = true, BusinessCode = 0, Message = string.Empty });
        }

        return Task.FromResult(entry.Request.GrantDigest != request.GrantDigest || entry.Request.OrderId != request.OrderId
            ? Business(4110, "payload-mismatch")
            : Receipt(entry, entry.Granted, entry.Request));
    }

    public Task<FulfillmentResponse> RevokeAsync(PlayerRefundOrderRequest request)
    {
        if (!_ledger.TryGetValue(WireBodies.PurchaseKey(request.OrderId), out var purchase))
        {
            return Task.FromResult(Business(4111, "refund-no-purchase"));
        }

        if (purchase.Request.GrantDigest != request.GrantDigest || purchase.Request.OrderId != request.OrderId)
        {
            return Task.FromResult(Business(4110, "payload-mismatch"));
        }

        _refunded.Add(purchase.Request.IdempotencyKey);
        return Task.FromResult(new FulfillmentResponse
        {
            TransportSucceeded = true,
            BusinessCode = 0,
            Message = "refund-recorded-not-deducted",
            Receipt = new PlayerSendItemReceiptResponse
            {
                Granted = false, Final = true, ReceiptId = $"refund-{++_receiptSequence}", CommittedAt = Clock,
                OrderId = request.OrderId, IdempotencyKey = request.IdempotencyKey, GrantDigest = request.GrantDigest,
            },
        });
    }

    public Task<JsonObject> FixtureStateAsync(string orderId)
    {
        JsonObject state;
        if (_ledger.TryGetValue(WireBodies.PurchaseKey(orderId), out var entry))
        {
            state = new JsonObject
            {
                ["status"] = entry.Granted ? "granted" : "review",
                ["entries"] = entry.Granted
                    ? new JsonArray(new JsonObject { ["orderKey"] = entry.Request.IdempotencyKey, ["productType"] = "currency", ["revision"] = 1 })
                    : new JsonArray(),
                ["refundRequestedAt"] = _refunded.Contains(entry.Request.IdempotencyKey) ? Clock : 0,
            };
        }
        else
        {
            state = new JsonObject { ["status"] = "missing", ["entries"] = new JsonArray(), ["refundRequestedAt"] = 0 };
        }

        return Task.FromResult(state);
    }

    private static bool SamePayload(PlayerSendItemRequest left, PlayerSendItemRequest right) =>
        left.GrantDigest == right.GrantDigest && left.OrderId == right.OrderId && left.ProductId == right.ProductId
        && left.Amount == right.Amount && left.AccountId == right.AccountId && left.PlayerId == right.PlayerId
        && left.ApplicationId == right.ApplicationId && left.AreaId == right.AreaId && left.GrantSpec == right.GrantSpec;

    private static FulfillmentResponse Business(int code, string message) => new() { TransportSucceeded = true, BusinessCode = code, Message = message };

    private FulfillmentResponse Receipt(Entry entry, bool granted, PlayerSendItemRequest request) => new()
    {
        TransportSucceeded = true,
        BusinessCode = 0,
        Message = granted ? string.Empty : "season-missing",
        Receipt = new PlayerSendItemReceiptResponse
        {
            Granted = granted, Final = true, ReceiptId = entry.ReceiptId, CommittedAt = entry.CommittedAt,
            OrderId = request.OrderId, IdempotencyKey = request.IdempotencyKey, GrantDigest = request.GrantDigest,
        },
    };
}
