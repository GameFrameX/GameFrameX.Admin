using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;
using FulfillmentWireInterop;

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

static string CatalogPath()
{
    return Environment.GetEnvironmentVariable("GFX_GAME_WIRE_CATALOG") is { Length: > 0 } path ? path : DefaultCatalogPath;
}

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