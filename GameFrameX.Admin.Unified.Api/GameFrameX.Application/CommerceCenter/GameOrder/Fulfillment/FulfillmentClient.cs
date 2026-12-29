using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Json;
using GameFrameX.Application.ServerCenter;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 发货线协议客户端：把发放、核对、扣除请求发到订单所属区服的游戏服，并把统一信封解析成回执。
/// 传输失败或信封不可读一律视为结果未知，由投递器按原意图核对，绝不换键或新发。
/// </summary>
public sealed class FulfillmentClient
{
    /// <summary>发放路由。</summary>
    public const string GrantRoute = "req_player_send_item";

    /// <summary>回执核对路由。</summary>
    public const string QueryRoute = "query_player_send_item";

    /// <summary>退款扣除路由。</summary>
    public const string RevokeRoute = "req_player_refund_order";

    private readonly IHttpClientFactory _httpClientFactory;

    public FulfillmentClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>向区服游戏服发放道具。</summary>
    public Task<FulfillmentResponse> GrantAsync(GameAreaEntity area, PlayerSendItemRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, GrantRoute, request, cancellationToken);
    }

    /// <summary>按意图键只读核对游戏服的持久回执。</summary>
    public Task<FulfillmentResponse> QueryAsync(GameAreaEntity area, PlayerSendItemQueryRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, QueryRoute, request, cancellationToken);
    }

    /// <summary>按意图键从角色身上扣回已发放的道具。</summary>
    public Task<FulfillmentResponse> RevokeAsync(GameAreaEntity area, PlayerRefundOrderRequest request, CancellationToken cancellationToken)
    {
        return PostAsync(area, RevokeRoute, request, cancellationToken);
    }

    private async Task<FulfillmentResponse> PostAsync(GameAreaEntity area, string route, object request, CancellationToken cancellationToken)
    {
        string raw;
        try
        {
            using (var client = _httpClientFactory.CreateClient())
            {
                raw = await client.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, route), request, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or TimeoutException or InvalidOperationException)
        {
            // 传输失败意味着结果未知：既不能当失败重发，也不能当已发。
            return new FulfillmentResponse { Error = "transport:" + exception.GetType().Name };
        }

        return Parse(raw);
    }

    /// <summary>
    /// 解析统一信封：成功码且 data 可读为回执才算拿到结果；带数字业务码的失败是明确拒绝；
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

            PlayerSendItemReceiptResponse? receipt = null;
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
                        receipt = JsonHelper.Deserialize<PlayerSendItemReceiptResponse>(receiptJson);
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
