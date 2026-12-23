using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 假游戏服：按履约协议 v1 验证签名（原始字节、时间窗、随机数防重放、目标作用域），按意图键幂等持久回执，并可注入丢应答、未知、拒绝等故障。
/// 它同时是游戏服验签语义的参考实现；真实游戏服接收端按同一协议独立实现并用同一夹具验证。
/// </summary>
internal sealed class FakeGameServerHandler : HttpMessageHandler
{
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, byte> _seenNonces = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Receipt> _receipts = new(StringComparer.Ordinal);
    private long _revision;

    public FakeGameServerHandler(TimeProvider clock, IDictionary<string, string> publicKeysByKid, long skewSeconds = 300)
    {
        _clock = clock;
        PublicKeysByKid = publicKeysByKid;
        SkewSeconds = skewSeconds;
    }

    public IDictionary<string, string> PublicKeysByKid { get; }

    public string ExpectedTarget { get; set; } = string.Empty;

    public long SkewSeconds { get; }

    /// <summary>游戏服时钟相对测试时钟的偏移秒数，用于验证时间窗。</summary>
    public long ClockOffsetSeconds { get; set; }

    public int FulfillCalls { get; private set; }

    public int ReceiptCalls { get; private set; }

    public int RejectedCalls { get; private set; }

    public List<string> SeenEventIds { get; } = new();

    public List<string> SeenNonces { get; } = new();

    public List<string> SeenTargets { get; } = new();

    /// <summary>下一次履约请求在持久回执之后丢弃应答（模拟 ACK 丢失）。</summary>
    public bool DropNextAckAfterPersist { get; set; }

    /// <summary>下一次履约请求直接返回传输错误（未处理）。</summary>
    public bool FailNextTransport { get; private set; }

    /// <summary>下一次履约请求的应答码覆盖（2 未知、3 拒绝、4 需核对）。</summary>
    public int? NextFulfillCode { get; set; }
    public PurchaseOrderFulfillAcknowledgement? QueryResult { get; set; }

    /// <summary>下一次应答把 orderId 改为错误值，模拟错回执。</summary>
    public bool TamperNextAckOrderId { get; set; }

    public string? OmitAckField { get; set; }
    public Func<Task>? AfterGrant { get; set; }

    public int ReceiptCount => _receipts.Count;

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

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var wireBody = request.Content == null ? Array.Empty<byte>() : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        using (var wrapper = JsonDocument.Parse(wireBody))
        {
            var body = Convert.FromBase64String(wrapper.RootElement.GetProperty("payload").GetString()!);
            if (path == PurchaseOrderFulfillmentProtocol.FulfillPath)
            {
                FulfillCalls++;
            }
            else { if (path == PurchaseOrderFulfillmentProtocol.ReceiptPath)
            {
                ReceiptCalls++;
            }
            else
            {
                return Json(new PurchaseOrderFulfillAcknowledgement { Code = PurchaseOrderFulfillmentProtocol.CodeRejected, Message = "unknown path" });
            } }

            if (!TryVerify(request, path, body, out var rejectReason))
            {
                RejectedCalls++;
                return Json(new PurchaseOrderFulfillAcknowledgement { Code = PurchaseOrderFulfillmentProtocol.CodeRejected, Message = rejectReason });
            }

            using (var document = JsonDocument.Parse(body))
            {
                var root = document.RootElement;
                var key = root.GetProperty("fulfillmentKey").GetString()!;
                if (path == PurchaseOrderFulfillmentProtocol.FulfillPath)
                {
                    if (FailNextTransport)
                    {
                        FailNextTransport = false;
                        throw new HttpRequestException("injected transport failure before processing");
                    }

                    SeenEventIds.Add(root.GetProperty("eventId").GetString()!);
                    var grantSpec = root.GetProperty("grantSpec");
                    var grantDigest = PurchaseOrderCanonicalJson.Sha256Hex(PurchaseOrderCanonicalJson.Canonicalize(grantSpec));
                    if (grantDigest != root.GetProperty("grantDigest").GetString())
                    {
                        RejectedCalls++;
                        return Json(new PurchaseOrderFulfillAcknowledgement { Code = PurchaseOrderFulfillmentProtocol.CodeRejected, Message = "grant digest mismatch" });
                    }

                    if (NextFulfillCode is { } forced)
                    {
                        NextFulfillCode = null;
                        return Json(new PurchaseOrderFulfillAcknowledgement
                        {
                            SchemaVersion = 1, Code = forced, Message = "injected", FulfillmentKey = key,
                            OrderId = root.GetProperty("orderId").GetString(), GrantDigest = grantDigest,
                            Granted = false, Final = forced == PurchaseOrderFulfillmentProtocol.CodeRejected
                        });
                    }

                    var fresh = !_receipts.ContainsKey(key);
                    var existing = _receipts.GetOrAdd(key, _ => new Receipt(Guid.NewGuid().ToString("D"), Interlocked.Increment(ref _revision).ToString(), grantDigest));
                    var tamper = TamperNextAckOrderId;
                    TamperNextAckOrderId = false;
                    var ack = new PurchaseOrderFulfillAcknowledgement
                    {
                        SchemaVersion = 1,
                        Code = fresh ? PurchaseOrderFulfillmentProtocol.CodeGranted : PurchaseOrderFulfillmentProtocol.CodeAlreadyGranted,
                        FulfillmentKey = key,
                        OrderId = tamper ? "PO261217WRONGORDER00000000000" : root.GetProperty("orderId").GetString(),
                        Granted = true,
                        Final = true,
                        ReceiptId = existing.ReceiptId,
                        EntitlementRevision = existing.Revision,
                        GrantDigest = grantDigest,
                        CommittedAt = _clock.GetUtcNow().ToUnixTimeSeconds(),
                    };
                    if (DropNextAckAfterPersist)
                    {
                        DropNextAckAfterPersist = false;
                        throw new HttpRequestException("injected ACK loss after persist");
                    }

                    if (AfterGrant != null) { await AfterGrant(); }
                    if (OmitAckField != null)
                    {
                        var incomplete = JsonNode.Parse(PurchaseOrderFulfillmentProtocol.Serialize(ack))!.AsObject();
                        incomplete.Remove(OmitAckField);
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(incomplete.ToJsonString()) };
                    }
                    return Json(ack);
                }

                if (QueryResult != null) { return Json(QueryResult); }
                if (!_receipts.TryGetValue(key, out var receipt))
                {
                    return Json(new PurchaseOrderFulfillAcknowledgement { Code = PurchaseOrderFulfillmentProtocol.CodeUnknown, Message = "no record" });
                }

                return Json(new PurchaseOrderFulfillAcknowledgement
                {
                    SchemaVersion = 1,
                    Code = PurchaseOrderFulfillmentProtocol.CodeAlreadyGranted,
                    FulfillmentKey = key,
                    OrderId = root.GetProperty("orderId").GetString(),
                    Granted = true,
                    Final = true,
                    ReceiptId = receipt.ReceiptId,
                    EntitlementRevision = receipt.Revision,
                    GrantDigest = receipt.GrantDigest,
                    CommittedAt = _clock.GetUtcNow().ToUnixTimeSeconds(),
                });
            }
        }
    }

    private bool TryVerify(HttpRequestMessage request, string path, byte[] body, out string reason)
    {
        reason = string.Empty;
        if (request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.ProtocolHeader).Single() != PurchaseOrderFulfillmentProtocol.Version)
        {
            reason = "protocol";
            return false;
        }

        var kid = request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.KidHeader).Single();
        var timestamp = long.Parse(request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.TimestampHeader).Single());
        var nonce = request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.NonceHeader).Single();
        var target = request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.TargetHeader).Single();
        var signature = request.Headers.GetValues(PurchaseOrderFulfillmentProtocol.SignatureHeader).Single();
        SeenNonces.Add(nonce);
        SeenTargets.Add(target);
        if (!PublicKeysByKid.TryGetValue(kid, out var publicKey))
        {
            reason = "kid";
            return false;
        }

        if (Math.Abs(timestamp - (_clock.GetUtcNow().ToUnixTimeSeconds() + ClockOffsetSeconds)) > SkewSeconds)
        {
            reason = "timestamp";
            return false;
        }

        if (!_seenNonces.TryAdd(nonce, 0))
        {
            reason = "nonce";
            return false;
        }

        if (target != ExpectedTarget)
        {
            reason = "target";
            return false;
        }

        var content = PurchaseOrderFulfillmentProtocol.BuildSigningString(kid, timestamp, nonce, target, "POST", path, body);
        if (!PurchaseOrderFulfillmentCryptography.Verify(publicKey, content, signature))
        {
            reason = "signature";
            return false;
        }

        return true;
    }

    private static HttpResponseMessage Json(PurchaseOrderFulfillAcknowledgement ack)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(PurchaseOrderFulfillmentProtocol.Serialize(ack)),
        };
    }

    private sealed record Receipt(string ReceiptId, string Revision, string GrantDigest);
}
