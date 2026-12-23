using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 履约协议客户端：组请求体、按目标选择私钥、对原始字节签名并发送，再解析游戏服应答。签名私钥只来自服务端配置。
/// </summary>
/// <remarks>
/// Fulfillment protocol client: builds the body, selects the private key for the target, signs the raw bytes, sends the request and parses
/// the game-server response. Signing private keys come only from server configuration.
/// </remarks>
public sealed class PurchaseOrderFulfillmentClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PurchaseOrderContractOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 创建客户端。
    /// </summary>
    /// <remarks>
    /// Creates the client.
    /// </remarks>
    /// <param name="httpClientFactory">HTTP 客户端工厂 / HTTP client factory</param>
    /// <param name="options">契约配置 / Contract options</param>
    /// <param name="clock">时钟 / Clock</param>
    public PurchaseOrderFulfillmentClient(IHttpClientFactory httpClientFactory, PurchaseOrderContractOptions options, TimeProvider clock)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _clock = clock;
    }

    /// <summary>
    /// 解析某作用域的签名目标：区服级优先，其次该应用与环境的全部区服。
    /// </summary>
    /// <remarks>
    /// Resolves the signing target of a scope: the area-level entry first, then the all-areas entry of the application and environment.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <param name="areaId">区服主键 / Area primary key</param>
    /// <returns>签名目标；未配置返回 null / Signing target, or null when not configured</returns>
    public PurchaseOrderFulfillmentTargetOptions? ResolveTarget(long applicationId, string environment, long areaId)
    {
        return _options.FulfillmentTargets.FirstOrDefault(target => target.ApplicationId == applicationId && target.AreaId == areaId && target.Environment == environment)
               ?? _options.FulfillmentTargets.FirstOrDefault(target => target.ApplicationId == applicationId && target.AreaId == 0 && target.Environment == environment);
    }

    /// <summary>
    /// 发送履约通知。每次合法重投使用新的时间戳与随机数，eventId、意图键、订单与摘要保持不变。
    /// </summary>
    /// <remarks>
    /// Sends the fulfillment notification. Each legitimate redelivery uses a new timestamp and nonce while eventId, intent key, order and digest stay stable.
    /// </remarks>
    /// <param name="order">订单 / Order</param>
    /// <param name="intent">待发意图 / Delivery intent</param>
    /// <param name="catalogDigest">目录摘要 / Catalog digest</param>
    /// <param name="baseUrl">游戏服 HTTP 基地址 / Game-server HTTP base URL</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>请求结果 / Request result</returns>
    public Task<PurchaseOrderFulfillResponse> SendFulfillAsync(GamePurchaseOrderEntity order, GamePurchaseOrderFulfillmentEntity intent,
        string catalogDigest, string baseUrl, CancellationToken cancellationToken)
    {
        var notification = new PurchaseOrderFulfillNotification
        {
            EventId = intent.EventId,
            ApplicationId = order.ApplicationId.ToString(CultureInfo.InvariantCulture),
            AreaId = order.AreaId.ToString(CultureInfo.InvariantCulture),
            Env = order.Environment,
            AccountId = order.AccountId,
            PlayerId = order.PlayerId,
            OrderId = order.PublicOrderId,
            FulfillmentKey = intent.FulfillmentKey,
            ProviderTransactionRef = order.ProviderTransactionId,
            Channel = order.Channel,
            ProductId = order.ProductId,
            OfferKey = order.OfferKey,
            ProductType = order.ProductType,
            AmountMinor = order.AmountMinor,
            Currency = order.Currency,
            CatalogVersion = order.CatalogVersion,
            CatalogDigest = catalogDigest,
            SeasonId = order.SeasonId,
            SeasonStartAt = order.SeasonStartAt ?? 0,
            SeasonEndAt = order.SeasonEndAt ?? 0,
            PaymentObservedAt = order.PaymentObservedAt ?? 0,
            Selection = order.SelectionJson == null ? null : JsonSerializer.Deserialize<JsonElement>(order.SelectionJson),
            GrantSpec = JsonSerializer.Deserialize<JsonElement>(order.GrantSpecJson),
            GrantDigest = order.GrantDigest,
            PaidAt = order.PaidAt ?? 0,
        };
        return SendAsync(PurchaseOrderFulfillmentProtocol.FulfillPath, notification, order.ApplicationId, order.AreaId, order.Environment, baseUrl, cancellationToken);
    }

    /// <summary>
    /// 向游戏服查询同一意图的持久回执（只读）。
    /// </summary>
    /// <remarks>
    /// Queries the game server for the persistent receipt of the same intent (read-only).
    /// </remarks>
    /// <param name="order">订单 / Order</param>
    /// <param name="intent">待发意图 / Delivery intent</param>
    /// <param name="baseUrl">游戏服 HTTP 基地址 / Game-server HTTP base URL</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>请求结果 / Request result</returns>
    public Task<PurchaseOrderFulfillResponse> QueryReceiptAsync(GamePurchaseOrderEntity order, GamePurchaseOrderFulfillmentEntity intent,
        string baseUrl, CancellationToken cancellationToken)
    {
        var query = new PurchaseOrderReceiptQuery
        {
            ApplicationId = order.ApplicationId.ToString(CultureInfo.InvariantCulture),
            AreaId = order.AreaId.ToString(CultureInfo.InvariantCulture),
            Env = order.Environment,
            OrderId = order.PublicOrderId,
            FulfillmentKey = intent.FulfillmentKey,
        };
        return SendAsync(PurchaseOrderFulfillmentProtocol.ReceiptPath, query, order.ApplicationId, order.AreaId, order.Environment, baseUrl, cancellationToken);
    }

    private async Task<PurchaseOrderFulfillResponse> SendAsync(string path, object body, long applicationId, long areaId, string environment,
        string baseUrl, CancellationToken cancellationToken)
    {
        var target = ResolveTarget(applicationId, environment, areaId);
        if (target == null)
        {
            return new PurchaseOrderFulfillResponse { Error = "no-signing-target" };
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment) ||
            (endpoint.Scheme != Uri.UriSchemeHttps && !(environment == "sandbox" && endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)))
        {
            return new PurchaseOrderFulfillResponse { Error = "untrusted-receiver-origin" };
        }

        var payloadBytes = PurchaseOrderFulfillmentProtocol.Serialize(body);
        // 线上请求体为 {"payload":"<base64>"} 包装：签名与摘要针对解码后的通知字节，接收端取回的是逐字节相同的内容，
        // 不依赖接收框架对 JSON 的再序列化行为。
        var bodyBytes = PurchaseOrderFulfillmentProtocol.Serialize(new Dictionary<string, string> { ["payload"] = Convert.ToBase64String(payloadBytes) });
        var timestamp = _clock.GetUtcNow().ToUnixTimeSeconds();
        var nonce = PurchaseOrderFulfillmentProtocol.NewNonce();
        var scope = PurchaseOrderFulfillmentProtocol.BuildTarget(applicationId, areaId, environment);
        var method = "POST";
        var signature = PurchaseOrderFulfillmentCryptography.Sign(target.PrivateKeyPem,
            PurchaseOrderFulfillmentProtocol.BuildSigningString(target.Kid, timestamp, nonce, scope, method, path, payloadBytes));

        using (var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + path) { Content = new ByteArrayContent(bodyBytes) })
        {
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.ProtocolHeader, PurchaseOrderFulfillmentProtocol.Version);
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.KidHeader, target.Kid);
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.NonceHeader, nonce);
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.TargetHeader, scope);
            request.Headers.Add(PurchaseOrderFulfillmentProtocol.SignatureHeader, signature);

            using (var client = _httpClientFactory.CreateClient(nameof(PurchaseOrderFulfillmentClient)))
            {
                try
                {
                    using (var response = await client.SendAsync(request, cancellationToken))
                    {
                        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
                        PurchaseOrderFulfillAcknowledgement? ack = null;
                        if (!string.IsNullOrWhiteSpace(raw))
                        {
                            try
                            {
                                ack = PurchaseOrderFulfillmentProtocol.ReadAcknowledgement(raw);
                            }
                            catch (JsonException)
                            {
                                ack = null;
                            }
                        }

                        return new PurchaseOrderFulfillResponse
                        {
                            TransportSucceeded = true,
                            HttpStatus = (int)response.StatusCode,
                            Ack = ack,
                            RawBody = raw,
                        };
                    }
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or TimeoutException)
                {
                    // 传输失败意味着结果未知：既不能当失败重发新意图，也不能当已发；由调用方按原意图核对。
                    return new PurchaseOrderFulfillResponse { Error = "transport:" + exception.GetType().Name };
                }
            }
        }
    }
}
