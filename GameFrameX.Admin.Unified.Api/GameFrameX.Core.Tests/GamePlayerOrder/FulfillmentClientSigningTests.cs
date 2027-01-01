using System.Text;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Tests.GamePlayerOrder;

/// <summary>
/// 发货线协议 v2 签名（游戏服框架 HttpSignVersion=2 口径）：
/// 1) 契约向量逐字通过 —— 规范串与签名都与两端共用的 vectors.json 一致；
/// 2) 实际发出的请求体带 timestamp / nonce / sign，按发出的字节重算可验签；
/// 3) 未配置密钥时不发送任何请求。
/// </summary>
public sealed class FulfillmentClientSigningTests
{
    private const string VectorFile = "fulfillment-wire-vectors.json";

    [Fact]
    public void ContractVectors_CanonicalAndSign_MatchByteForByte()
    {
        var document = LoadVectors();
        var secret = document.RootElement.GetProperty("secret").GetString()!;
        var vectors = document.RootElement.GetProperty("vectors").EnumerateArray().ToList();

        Assert.Equal(3, vectors.Count);
        foreach (var vector in vectors)
        {
            var command = vector.GetProperty("command").GetString()!;
            var bodyWithoutSign = vector.GetProperty("bodyWithoutSign").GetString()!;
            var expectedBody = vector.GetProperty("body").GetString()!;
            var expectedCanonical = vector.GetProperty("canonical").GetString()!;
            var expectedSign = vector.GetProperty("sign").GetString()!;

            using var body = JsonDocument.Parse(bodyWithoutSign);
            var canonical = FulfillmentClient.BuildCanonical(command, body.RootElement);

            Assert.Equal(expectedCanonical, canonical);
            Assert.Equal(expectedSign, CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes(secret), canonical));

            // 签名后的最终请求体必须与契约向量逐字相同（含 sign 字段位置）。
            var signed = FulfillmentClient.Sign(command, bodyWithoutSign, secret);
            Assert.Equal(expectedBody, signed);
        }
    }

    [Fact]
    public async Task GrantAsync_SentBody_CarriesVerifiableSignature()
    {
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var client = CreateClient(handler, FulfillmentTestOptions.SignSecret);

        var response = await client.GrantAsync(Area(), GrantRequest(), CancellationToken.None);

        Assert.Null(response.Error);
        Assert.Equal(1, handler.RequestBodies.Count);
        AssertSigned(handler.RequestBodies[0], FulfillmentClient.GrantRoute, FulfillmentTestOptions.SignSecret);
    }

    [Fact]
    public async Task QueryAsync_SentBody_CarriesVerifiableSignature()
    {
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        handler.SetJson("/game/api/query_player_send_item", HttpJsonResultData<string>.Success("{\"granted\":false,\"final\":false}").ToString());
        var client = CreateClient(handler, FulfillmentTestOptions.SignSecret);

        var response = await client.QueryAsync(Area(), new GamePlayerOrderQueryDeliveryRequest
        {
            IdempotencyKey = "purchase:12001:KC20261229000001",
            OrderId = "KC20261229000001",
            PlayerId = 2001,
            GrantDigest = "4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945"
        }, CancellationToken.None);

        Assert.Null(response.Error);
        Assert.Equal(1, handler.RequestBodies.Count);
        AssertSigned(handler.RequestBodies[0], FulfillmentClient.QueryRoute, FulfillmentTestOptions.SignSecret);
    }

    [Fact]
    public async Task RevokeAsync_SentBody_CarriesVerifiableSignature()
    {
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var client = CreateClient(handler, FulfillmentTestOptions.SignSecret);

        var response = await client.RevokeAsync(Area(), new GamePlayerOrderRefundRequest
        {
            IdempotencyKey = "refund:12001:KC20261229000001",
            ApplicationId = 12001,
            AreaId = 901,
            AccountId = "1001",
            PlayerId = 2001,
            IsRecharge = true,
            ProductId = 100003,
            OrderId = "KC20261229000001",
            Items = new List<PropertyItemResponse>(),
            GrantDigest = "4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945",
            Amount = 600,
            Channel = "wechatminigame",
            PayChannel = "wechatminigame",
            Platform = "android",
            IsSandbox = true,
            Reason = "user-request"
        }, CancellationToken.None);

        Assert.Null(response.Error);
        Assert.Equal(1, handler.RequestBodies.Count);
        using (var body = JsonDocument.Parse(handler.RequestBodies[0]))
        {
            Assert.Equal(2001, body.RootElement.GetProperty("PlayerId").GetInt64());
            Assert.False(body.RootElement.TryGetProperty("RoleId", out _));
        }

        // 时间戳、随机数和签名每次变化，之前的业务字段必须与游戏服退款向量逐字一致。
        using (var document = LoadVectors())
        {
            var vector = document.RootElement.GetProperty("vectors").EnumerateArray()
                .Single(item => item.GetProperty("command").GetString() == FulfillmentClient.RevokeRoute);
            var expected = vector.GetProperty("bodyWithoutSign").GetString()!;
            var timestampIndex = expected.IndexOf(",\"timestamp\":", StringComparison.Ordinal);
            Assert.True(timestampIndex > 0);
            Assert.StartsWith(expected[..timestampIndex] + ",\"timestamp\":", handler.RequestBodies[0], StringComparison.Ordinal);
        }

        AssertSigned(handler.RequestBodies[0], FulfillmentClient.RevokeRoute, FulfillmentTestOptions.SignSecret);
    }

    [Fact]
    public async Task EmptySecret_SendsNothingAndReportsSignNotConfigured()
    {
        var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
        var client = CreateClient(handler, string.Empty);

        var grant = await client.GrantAsync(Area(), GrantRequest(), CancellationToken.None);
        var query = await client.QueryAsync(Area(), new GamePlayerOrderQueryDeliveryRequest { IdempotencyKey = "k", OrderId = "o", PlayerId = 1, GrantDigest = "d" }, CancellationToken.None);
        var revoke = await client.RevokeAsync(Area(), new GamePlayerOrderRefundRequest { IdempotencyKey = "k", OrderId = "o" }, CancellationToken.None);

        Assert.Equal(FulfillmentClient.SignNotConfigured, grant.Error);
        Assert.Equal(FulfillmentClient.SignNotConfigured, query.Error);
        Assert.Equal(FulfillmentClient.SignNotConfigured, revoke.Error);
        Assert.Empty(handler.RequestBodies);
        Assert.Empty(handler.RequestPaths);
    }

    /// <summary>按实际发出的字节重算规范串与签名：必须与请求体中的 sign 一致。</summary>
    private static void AssertSigned(string body, string command, string secret)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var sign = root.GetProperty("sign").GetString()!;
        var timestamp = root.GetProperty("timestamp").GetString()!;
        var nonce = root.GetProperty("nonce").GetString()!;

        Assert.Equal(32, nonce.Length);
        Assert.All(nonce, character => Assert.True(Uri.IsHexDigit(character) && !char.IsUpper(character)));
        Assert.True(long.TryParse(timestamp, out _));
        Assert.Equal(sign, CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes(secret), FulfillmentClient.BuildCanonical(command, root)));
    }

    private static FulfillmentClient CreateClient(HttpMessageHandler handler, string secret)
    {
        return new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), new FulfillmentOptions { HttpSignSecret = secret });
    }

    private static GameAreaEntity Area()
    {
        return new GameAreaEntity { HttpManageUrl = "https://game-server.test", FulfillmentApiPrefix = "/game/api/" };
    }

    private static GamePlayerOrderSendItemRequest GrantRequest()
    {
        return new GamePlayerOrderSendItemRequest
        {
            IdempotencyKey = "purchase:12001:KC20261229000001",
            ApplicationId = 12001,
            AreaId = 901,
            OrderId = "KC20261229000001",
            AccountId = "1001",
            PlayerId = 2001,
            IsRecharge = true,
            ProductId = 100003,
            Items = new List<PropertyItemResponse>(),
            GrantDigest = "4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945",
            Amount = 600,
            Channel = "wechatminigame",
            PayChannel = "wechatminigame",
            Platform = "android",
            IsSandbox = true,
            GrantSpec = "{\"currencyAmount\":160,\"currencyId\":\"Gem\",\"grantKind\":\"typed\",\"rewardType\":\"offerCurrency\"}",
            PaidAt = 1766966400,
            TransactionReference = "wx-txn-0001"
        };
    }

    private static JsonDocument LoadVectors()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "GamePlayerOrder", VectorFile);
        Assert.True(File.Exists(path), $"缺少契约向量文件：{path}");
        return JsonDocument.Parse(File.ReadAllText(path));
    }
}