using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 假游戏服：实现角色中心的发货线协议。按意图键幂等持久回执，同一键重投返回同一回执，绝不重复发放；
/// 核对只读返回既有回执；并可注入丢应答、传输失败、明确拒绝、错回执等故障。
/// 它是游戏服对端的参考实现，真实游戏服按同一契约独立实现。
/// </summary>
internal sealed class FakeGameServerHandler : HttpMessageHandler
{
    public const string GrantRoute = "req_player_send_item";

    public const string QueryRoute = "query_player_send_item";

    public const string RevokeRoute = "req_player_refund_order";

    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, Receipt> _receipts = new(StringComparer.Ordinal);

    public FakeGameServerHandler(TimeProvider clock)
    {
        _clock = clock;
    }

    public string? TransactionQueryJson { get; set; }

    public int GrantCalls { get; private set; }

    public int QueryCalls { get; private set; }

    public int RevokeCalls { get; private set; }

    public List<string> SeenKeys { get; } = new();

    public List<string> SeenOrders { get; } = new();

    public List<Dictionary<int, long>> SeenItems { get; } = new();

    /// <summary>收到的请求体原文（按到达顺序）：用于复核发货请求的字段与签名。</summary>
    public List<string> SeenBodies { get; } = new();

    /// <summary>
    /// 假游戏服是否按意图键幂等：true（缺省）是 FUL-DERIVE-05 落地后的目标形态，同键重投返回同一回执、不重复发放；
    /// false 模拟真实游戏服现状（无按键幂等、无回执查询），每次投递都会实际发放并生成新回执，核对永远查不到。
    /// </summary>
    public bool DeduplicateByKey { get; set; } = true;

    /// <summary>实际发放次数：去重模式下同一键只计一次，无去重模式等于投递请求数。断言「不得双发」以此为准。</summary>
    public int GrantsDelivered { get; private set; }

    /// <summary>下一次投递请求在持久回执之后丢弃应答（模拟应答丢失）。</summary>
    public bool DropNextAckAfterPersist { get; set; }

    /// <summary>下一次投递请求直接返回传输错误（未处理）。</summary>
    public bool FailNextTransport { get; private set; }

    /// <summary>下一次投递请求以该业务码明确拒绝（未发放）。</summary>
    public int? NextBusinessCode { get; set; }

    /// <summary>下一次核对或投递的应答返回未终局（尚无记录，且本次投递不持久回执）。</summary>
    public bool NextNotFinal { get; set; }

    /// <summary>下一次应答把 orderId 改为错误值，模拟错回执。</summary>
    public bool TamperNextAckOrderId { get; set; }

    /// <summary>下一次应答回显与意图不符的道具摘要，模拟「回执属于别的意图」。</summary>
    public string? TamperNextAckGrantDigest { get; set; }

    /// <summary>
    /// 下一次核对应答「权威未发放」：final 且 granted=false 并回显意图摘要——只有这种回执才允许投递器解锁一次重发。
    /// </summary>
    public string? NegativeReceiptId { get; set; }

    public long? NegativeCommittedAt { get; set; }

    public bool DenyNextGrant { get; set; }

    public bool RepeatDenial { get; set; }

    public bool NextNotGrantedFinal { get; set; }

    /// <summary>将否定回执中的指定字段替换为空白编号或零时间。</summary>
    public string? InvalidNegativeReceiptField { get; set; }

    /// <summary>下一次核对应答带业务失败码（HTTP 200 + 非零业务码、无回执）：业务码不证明是否发放，投递器必须只核对不重发。</summary>
    public bool NextQueryBusinessCode { get; set; }

    /// <summary>下一次应答省略该回执字段。</summary>
    public string? OmitAckField { get; set; }

    public Func<Task>? AfterGrant { get; set; }

    public int ReceiptCount => _receipts.Count;

    public IReadOnlyDictionary<string, Receipt> Receipts => _receipts;

    public HttpRequestError? BeforeSendFailure { get; set; }

    public void CompleteDelayedGrant(string key)
    {
        if (!DeduplicateByKey || !_receipts.ContainsKey(key))
        {
            GrantsDelivered++;
            PersistReceipt(key);
        }
    }

    public void FailNext()
    {
        FailNextTransport = true;
    }

    public Task<HttpResponseMessage> SendForTestAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return SendAsync(request, cancellationToken);
    }

    public void ClearReceipts()
    {
        _receipts.Clear();
    }

    /// <summary>模拟持有者失联前请求已到达游戏服：为该意图键预先持久化回执，供接管者按键核对。</summary>
    public void PersistReceipt(string key)
    {
        _receipts[key] = new Receipt(Guid.NewGuid().ToString("D"), _clock.GetUtcNow().ToUnixTimeSeconds());
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (TransactionQueryJson != null && path.EndsWith("/transactions", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TransactionQueryJson) };
        }

        using (var document = JsonDocument.Parse(request.Content == null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken)))
        {
            var root = document.RootElement;
            SeenBodies.Add(root.GetRawText());
            var key = ReadString(root, "idempotencyKey");
            var orderId = ReadString(root, "orderId");
            SeenKeys.Add(key);
            SeenOrders.Add(orderId);
            if (path.EndsWith(QueryRoute, StringComparison.Ordinal))
            {
                QueryCalls++;
                var requestedDigest = ReadString(root, "grantDigest");
                if (NextQueryBusinessCode)
                {
                    NextQueryBusinessCode = false;
                    return Envelope(404, "receipt not found", null);
                }

                if (NextNotGrantedFinal || RepeatDenial)
                {
                    NextNotGrantedFinal = false;
                    var negative = new Dictionary<string, object?>
                    {
                        ["granted"] = false,
                        ["final"] = true,
                        ["receiptId"] = InvalidNegativeReceiptField == "receiptId" ? " " : NegativeReceiptId ?? $"denied-{key}",
                        ["committedAt"] = InvalidNegativeReceiptField == "committedAt" ? 0 : NegativeCommittedAt ?? _clock.GetUtcNow().ToUnixTimeSeconds(),
                        ["orderId"] = orderId,
                        ["idempotencyKey"] = key,
                        ["grantDigest"] = TamperNextAckGrantDigest ?? requestedDigest
                    };
                    InvalidNegativeReceiptField = null;
                    TamperNextAckGrantDigest = null;
                    if (OmitAckField != null)
                    {
                        negative.Remove(OmitAckField);
                        OmitAckField = null;
                    }

                    return Envelope(negative);
                }

                if (NextNotFinal || !_receipts.TryGetValue(key, out var known))
                {
                    NextNotFinal = false;
                    return Envelope(new Dictionary<string, object?> { ["granted"] = false, ["final"] = false, ["orderId"] = orderId, ["idempotencyKey"] = key, ["grantDigest"] = requestedDigest });
                }

                return Envelope(AckOf(known, orderId, key, requestedDigest));
            }

            if (path.EndsWith(GrantRoute, StringComparison.Ordinal))
            {
                GrantCalls++;
            }
            else
            {
                if (path.EndsWith(RevokeRoute, StringComparison.Ordinal))
                {
                    RevokeCalls++;
                }
                else
                {
                    return Envelope(404, "unknown path", null);
                }
            }

            if (BeforeSendFailure is { } failure)
            {
                BeforeSendFailure = null;
                throw new HttpRequestException(failure, "injected before send",
                    new global::System.Net.Sockets.SocketException((int)global::System.Net.Sockets.SocketError.ConnectionRefused));
            }

            if (FailNextTransport)
            {
                FailNextTransport = false;
                throw new HttpRequestException("injected transport failure before processing");
            }

            SeenItems.Add(ReadItems(root));
            var grantDigest = ReadString(root, "grantDigest");
            if (DenyNextGrant)
            {
                DenyNextGrant = false;
                return Envelope(new Dictionary<string, object?>
                {
                    ["granted"] = false, ["final"] = true, ["receiptId"] = $"denied-{key}",
                    ["committedAt"] = _clock.GetUtcNow().ToUnixTimeSeconds(),
                    ["orderId"] = orderId, ["idempotencyKey"] = key, ["grantDigest"] = grantDigest
                });
            }

            if (NextBusinessCode is { } forced)
            {
                NextBusinessCode = null;
                return Envelope(forced, "injected", null);
            }

            if (NextNotFinal)
            {
                NextNotFinal = false;
                return Envelope(new Dictionary<string, object?> { ["granted"] = false, ["final"] = false, ["orderId"] = orderId, ["idempotencyKey"] = key, ["grantDigest"] = grantDigest });
            }

            Receipt receipt;
            if (DeduplicateByKey && _receipts.TryGetValue(key, out var existing))
            {
                receipt = existing;
            }
            else
            {
                receipt = new Receipt(Guid.NewGuid().ToString("D"), _clock.GetUtcNow().ToUnixTimeSeconds());
                _receipts[key] = receipt;
                GrantsDelivered++;
            }

            var ack = AckOf(receipt, TamperNextAckOrderId ? "PO261217WRONGORDER00000000000" : orderId, key, grantDigest);
            TamperNextAckOrderId = false;
            if (TamperNextAckGrantDigest != null)
            {
                ack["grantDigest"] = TamperNextAckGrantDigest;
                TamperNextAckGrantDigest = null;
            }

            // 回执已持久化：先执行发放后置钩子（例如此刻登记退款），再按注入丢弃应答。
            if (AfterGrant != null)
            {
                await AfterGrant();
            }

            if (DropNextAckAfterPersist)
            {
                DropNextAckAfterPersist = false;
                throw new HttpRequestException("injected ACK loss after persist");
            }

            if (OmitAckField != null)
            {
                ack.Remove(OmitAckField);
                OmitAckField = null;
            }

            return Envelope(ack);
        }
    }

    private static Dictionary<string, object?> AckOf(Receipt receipt, string orderId, string key, string grantDigest)
    {
        return new Dictionary<string, object?>
        {
            ["granted"] = true,
            ["final"] = true,
            ["receiptId"] = receipt.ReceiptId,
            ["committedAt"] = receipt.CommittedAt,
            ["orderId"] = orderId,
            ["idempotencyKey"] = key,
            ["grantDigest"] = grantDigest,
            ["items"] = new Dictionary<int, long>()
        };
    }

    /// <summary>统一信封：data 是回执的 JSON 字符串，与游戏服现有应答形态一致。</summary>
    private static HttpResponseMessage Envelope(int code, string message, object? data)
    {
        var envelope = new Dictionary<string, object?> { ["code"] = code, ["message"] = message, ["data"] = data == null ? null : JsonSerializer.Serialize(data, Wire) };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(envelope, Wire), Encoding.UTF8, "application/json") };
    }

    private static HttpResponseMessage Envelope(Dictionary<string, object?> receipt)
    {
        return Envelope(0, string.Empty, receipt);
    }

    private static string ReadString(JsonElement root, string name)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString() ?? string.Empty;
            }
        }

        return string.Empty;
    }

    private static Dictionary<int, long> ReadItems(JsonElement root)
    {
        var items = new Dictionary<int, long>();
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, "items", StringComparison.OrdinalIgnoreCase) || property.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in property.Value.EnumerateArray())
            {
                var id = 0;
                var count = 0L;
                foreach (var field in item.EnumerateObject())
                {
                    if (string.Equals(field.Name, "id", StringComparison.OrdinalIgnoreCase))
                    {
                        id = field.Value.GetInt32();
                    }
                    else
                    {
                        if (string.Equals(field.Name, "count", StringComparison.OrdinalIgnoreCase))
                        {
                            count = field.Value.GetInt64();
                        }
                    }
                }

                items[id] = items.TryGetValue(id, out var existing) ? existing + count : count;
            }
        }

        return items;
    }

    internal sealed record Receipt(string ReceiptId, long CommittedAt);
}