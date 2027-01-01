using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 发货线协议客户端：把发放、核对、扣除请求按游戏服框架 <c>HttpSignVersion=2</c> 签名后发到订单所属区服的游戏服，并把统一信封解析成回执。
/// 无法证明未发送的传输失败或信封不可读视为结果未知，由投递器按原意图核对，绝不换键或新发。
/// 签名密钥未配置时不发送任何请求（fail closed），返回 <see cref="SignNotConfigured"/>。
/// </summary>
public sealed class FulfillmentClient : IScopedDependency
{
    /// <summary>发放路由。</summary>
    public const string GrantRoute = "req_player_send_item";

    /// <summary>回执核对路由。</summary>
    public const string QueryRoute = "query_player_send_item";

    /// <summary>退款扣除路由。</summary>
    public const string RevokeRoute = "req_player_refund_order";

    /// <summary>签名密钥未配置时的错误码：未发送任何请求。</summary>
    public const string SignNotConfigured = "sign-not-configured";

    /// <summary>不参与规范串的三个签名字段。</summary>
    private static readonly HashSet<string> ExcludedFromCanonical = new(StringComparer.Ordinal) { "sign", "timestamp", "nonce" };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly FulfillmentOptions _options;

    public FulfillmentClient(IHttpClientFactory httpClientFactory, FulfillmentOptions options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
    }

    /// <summary>禁止跟随重定向，避免首跳已投递、下一跳解析失败被误判为未发送。</summary>
    public static void RegisterTransport(IServiceCollection services)
    {
        services.AddHttpClient(nameof(FulfillmentClient))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    }

    /// <summary>向区服游戏服发放道具。</summary>
    public Task<FulfillmentResponse> GrantAsync(GameAreaEntity area, GamePlayerOrderSendItemRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, GrantRoute, request, cancellationToken);
    }

    /// <summary>按意图键只读核对游戏服的持久回执。</summary>
    public Task<FulfillmentResponse> QueryAsync(GameAreaEntity area, GamePlayerOrderQueryDeliveryRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, QueryRoute, request, cancellationToken);
    }

    /// <summary>按意图键从角色身上扣回已发放的道具。</summary>
    public Task<FulfillmentResponse> RevokeAsync(GameAreaEntity area, GamePlayerOrderRefundRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, RevokeRoute, request, cancellationToken);
    }

    private async Task<FulfillmentResponse> PostAsync(GameAreaEntity area, string route, object request, CancellationToken cancellationToken)
    {
        var secret = _options.HttpSignSecret?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(secret))
            // 未配置密钥时请求尚未发出，可以在配置修复后按原键重试。
        {
            return new FulfillmentResponse { NotSent = true, Error = SignNotConfigured };
        }

        string raw;
        try
        {
            var body = SignBody(route, JsonHelper.Serialize(request, JsonHelper.DefaultOptions), secret);
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (var message = new HttpRequestMessage(HttpMethod.Post, GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, route)) { Content = content })
            using (var client = _httpClientFactory.CreateClient(nameof(FulfillmentClient)))
            {
                using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                raw = await response.Content.ReadAsStringAsync(cancellationToken);
            }
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.NameResolutionError ||
                                                     (exception.HttpRequestError == HttpRequestError.ConnectionError &&
                                                      exception.InnerException is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused }))
        {
            // 仅解析失败和建立连接被拒可以确认未发送。连接重置、超时和普通网络异常均不在此列。
            return new FulfillmentResponse { NotSent = true, Error = "transport:" + exception.HttpRequestError };
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or TimeoutException or InvalidOperationException)
        {
            // 传输失败意味着结果未知：既不能当失败重发，也不能当已发。
            return new FulfillmentResponse { Error = "transport:" + exception.GetType().Name };
        }

        return Parse(raw);
    }

    /// <summary>
    /// 为序列化后的请求体追加 <c>timestamp</c>（Unix 秒）、<c>nonce</c>（32 位小写十六进制）与 <c>sign</c>，返回实际发出的最终 JSON 文本。
    /// </summary>
    internal static string SignBody(string command, string bodyWithoutSign, string secret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        return Sign(command, WithSecurityFields(bodyWithoutSign, timestamp, nonce, string.Empty), secret);
    }

    /// <summary>
    /// 对已含 <c>timestamp</c>/<c>nonce</c> 的请求体计算签名并写入 <c>sign</c>。
    /// 规范串必须从实际发出的序列化结果重新解析得到：先带占位签名写出，再解析计算，最后只替换 <c>sign</c>。
    /// </summary>
    internal static string Sign(string command, string bodyWithPlaceholderSign, string secret)
    {
        var canonical = BuildCanonical(command, JsonDocument.Parse(bodyWithPlaceholderSign).RootElement);
        var node = JsonNode.Parse(bodyWithPlaceholderSign) as JsonObject ?? throw new InvalidOperationException("发货请求体必须是 JSON 对象");
        node["sign"] = CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes(secret), canonical);
        // 与首次序列化同一份集中管理的选项（同一编码器），保证占位签名体与最终签名体除 sign 外逐字节相同。
        return node.ToJsonString(JsonHelper.DefaultOptions);
    }

    /// <summary>规范串：<c>{command}\n{timestamp}\n{nonce}</c> 后接除 sign/timestamp/nonce 外的顶层键，按 Ordinal 排序，每项 <c>\n{k}={v}</c>；v 取 <see cref="JsonElement.ToString()"/>（字符串原文、数字原文、布尔为 True / False、数组与对象为原始 JSON 文本，null 为空串）。</summary>
    internal static string BuildCanonical(string command, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("发货请求体必须是 JSON 对象");
        }

        var builder = new StringBuilder(256);
        builder.Append(command).Append('\n').Append(RequiredString(root, "timestamp")).Append('\n').Append(RequiredString(root, "nonce"));
        foreach (var property in root.EnumerateObject().Where(property => !ExcludedFromCanonical.Contains(property.Name)).OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            builder.Append('\n').Append(property.Name).Append('=');
            // 框架口径：v 取 JsonElement.ToString()——字符串原文、数字原文、布尔为 CLR 名 True / False、数组与对象为原始 JSON 文本，null 为空串。
            builder.Append(property.Value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                _ => property.Value.ToString()
            });
        }

        return builder.ToString();
    }

    private static string WithSecurityFields(string body, string timestamp, string nonce, string sign)
    {
        var node = JsonNode.Parse(body) as JsonObject ?? throw new InvalidOperationException("发货请求体必须是 JSON 对象");
        node["timestamp"] = timestamp;
        node["nonce"] = nonce;
        node["sign"] = sign;
        return node.ToJsonString(JsonHelper.DefaultOptions);
    }

    private static string RequiredString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : throw new InvalidOperationException($"发货请求体缺少字符串字段 {name}");
    }

    /// <summary>
    /// 解析统一信封：成功码且 data 可读为回执才算拿到结果；非零业务码不能证明未发放；
    /// 其余（空体、非 JSON、无数字码、data 不可解析）都是未知。
    /// </summary>
    internal static FulfillmentResponse Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new FulfillmentResponse { Error = "envelope-empty", RawBody = raw };
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new FulfillmentResponse { Error = "envelope-unreadable", RawBody = raw };
            }

            if (!TryGetProperty(document.RootElement, "code", out var code) || code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var businessCode))
            {
                return new FulfillmentResponse { Error = "envelope-unreadable", RawBody = raw };
            }

            var message = TryGetProperty(document.RootElement, "message", out var messageElement) && messageElement.ValueKind == JsonValueKind.String
                ? messageElement.GetString() ?? string.Empty
                : string.Empty;
            if (businessCode != FulfillmentEnvelope.SuccessCode)
            {
                return new FulfillmentResponse { TransportSucceeded = true, BusinessCode = businessCode, Message = message, RawBody = raw };
            }

            GamePlayerOrderDeliveryReceiptResponse? receipt = null;
            if (TryGetProperty(document.RootElement, "data", out var data) && data.ValueKind is JsonValueKind.String or JsonValueKind.Object)
            {
                // 信封约定 data 为回执 JSON 字符串；兼容直接给出对象的应答。
                var receiptJson = data.ValueKind == JsonValueKind.String ? data.GetString() : data.GetRawText();
                if (!string.IsNullOrWhiteSpace(receiptJson))
                {
                    using var payload = JsonDocument.Parse(receiptJson);
                    var root = payload.RootElement;
                    if (root.ValueKind == JsonValueKind.Object &&
                        TryGetProperty(root, "granted", out var granted) && granted.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                        TryGetProperty(root, "final", out var final) && final.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                        (granted.GetBoolean() || (TryGetProperty(root, "receiptId", out var identifier) && identifier.ValueKind == JsonValueKind.String &&
                                                  TryGetProperty(root, "committedAt", out var committed) && committed.ValueKind == JsonValueKind.Number && committed.TryGetInt64(out _))))
                    {
                        receipt = JsonHelper.Deserialize<GamePlayerOrderDeliveryReceiptResponse>(receiptJson);
                    }
                }
            }

            return new FulfillmentResponse { TransportSucceeded = true, BusinessCode = businessCode, Message = message, Receipt = receipt, RawBody = raw };
        }
        catch (JsonException)
        {
            return new FulfillmentResponse { Error = "envelope-unreadable", RawBody = raw };
        }
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}