using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

namespace FulfillmentWireInterop;

/// <summary>自检用内存宿主：按 fulfillment-wire.md 第 4/5 节模拟账本应答，不验签、不访问网络。</summary>
internal sealed class SimulatedWireHost : IWireHost
{
    private const long Clock = 1800000900;

    private sealed record Entry(GamePlayerOrderSendItemRequest Request, bool Granted, long CommittedAt, string ReceiptId);

    private readonly Dictionary<string, Entry> _ledger = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refunded = new(StringComparer.Ordinal);
    private int _receiptSequence;

    public Task<FulfillmentResponse> GrantAsync(GamePlayerOrderSendItemRequest request, bool wrongSecret = false)
    {
        if (wrongSecret)
            // 真实宿主对错误签名答 401，FulfillmentClient 把它归为传输失败。
        {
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

    public Task<FulfillmentResponse> QueryAsync(GamePlayerOrderQueryDeliveryRequest request)
    {
        if (!_ledger.TryGetValue(request.IdempotencyKey, out var entry))
        {
            return Task.FromResult(new FulfillmentResponse { TransportSucceeded = true, BusinessCode = 0, Message = string.Empty });
        }

        return Task.FromResult(entry.Request.GrantDigest != request.GrantDigest || entry.Request.OrderId != request.OrderId
            ? Business(4110, "payload-mismatch")
            : Receipt(entry, entry.Granted, entry.Request));
    }

    public Task<FulfillmentResponse> RevokeAsync(GamePlayerOrderRefundRequest request)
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
            Receipt = new GamePlayerOrderDeliveryReceiptResponse
            {
                Granted = false, Final = true, ReceiptId = $"refund-{++_receiptSequence}", CommittedAt = Clock,
                OrderId = request.OrderId, IdempotencyKey = request.IdempotencyKey, GrantDigest = request.GrantDigest
            }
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
                ["refundRequestedAt"] = _refunded.Contains(entry.Request.IdempotencyKey) ? Clock : 0
            };
        }
        else
        {
            state = new JsonObject { ["status"] = "missing", ["entries"] = new JsonArray(), ["refundRequestedAt"] = 0 };
        }

        return Task.FromResult(state);
    }

    private static bool SamePayload(GamePlayerOrderSendItemRequest left, GamePlayerOrderSendItemRequest right)
    {
        return left.GrantDigest == right.GrantDigest && left.OrderId == right.OrderId && left.ProductId == right.ProductId
               && left.Amount == right.Amount && left.AccountId == right.AccountId && left.PlayerId == right.PlayerId
               && left.ApplicationId == right.ApplicationId && left.AreaId == right.AreaId && left.GrantSpec == right.GrantSpec;
    }

    private static FulfillmentResponse Business(int code, string message)
    {
        return new FulfillmentResponse { TransportSucceeded = true, BusinessCode = code, Message = message };
    }

    private FulfillmentResponse Receipt(Entry entry, bool granted, GamePlayerOrderSendItemRequest request)
    {
        return new FulfillmentResponse
        {
            TransportSucceeded = true,
            BusinessCode = 0,
            Message = granted ? string.Empty : "season-missing",
            Receipt = new GamePlayerOrderDeliveryReceiptResponse
            {
                Granted = granted, Final = true, ReceiptId = entry.ReceiptId, CommittedAt = entry.CommittedAt,
                OrderId = request.OrderId, IdempotencyKey = request.IdempotencyKey, GrantDigest = request.GrantDigest
            }
        };
    }
}