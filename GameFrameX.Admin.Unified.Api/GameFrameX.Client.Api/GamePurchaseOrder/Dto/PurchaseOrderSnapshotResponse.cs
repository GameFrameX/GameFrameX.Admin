using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>
/// 玩家直连订单的版本化只读快照。支付、履约、退款三态独立返回；状态值未知时调用方不得据此付款、发货或结案。
/// </summary>
/// <remarks>
/// Versioned read-only snapshot of a player-direct purchase order. Payment, delivery and refund states are returned independently;
/// an unknown state value must never drive a payment, a grant or a closure on the caller side.
/// </remarks>
public sealed class PurchaseOrderSnapshotResponse
{
    /// <summary>
    /// 公开且稳定的单号（不透明字符串）。
    /// </summary>
    /// <remarks>
    /// Public and stable order identifier (opaque string).
    /// </remarks>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 建单请求的客户端请求键，仅建单应答回显。
    /// </summary>
    /// <remarks>
    /// Client request key of the create request; echoed only in create responses.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClientRequestId { get; set; }

    /// <summary>
    /// 订单角色的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the order role.
    /// </remarks>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 订单区服的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the order area.
    /// </remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>
    /// 目录商品编号。
    /// </summary>
    /// <remarks>
    /// Catalog product identifier.
    /// </remarks>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 报价键。
    /// </summary>
    /// <remarks>
    /// Offer key.
    /// </remarks>
    public string OfferKey { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道标识。
    /// </summary>
    /// <remarks>
    /// Payment channel identifier.
    /// </remarks>
    public string Channel { get; set; } = string.Empty;

    /// <summary>
    /// 下单时的服务端交易环境。
    /// </summary>
    /// <remarks>
    /// Server trade environment at creation time.
    /// </remarks>
    public string Env { get; set; } = string.Empty;

    /// <summary>
    /// 权威金额，整数最小货币单位（人民币为分）。
    /// </summary>
    /// <remarks>
    /// Authoritative amount in integer minor currency units (fen for CNY).
    /// </remarks>
    public long AmountMinor { get; set; }

    /// <summary>
    /// ISO 4217 三字母币种。
    /// </summary>
    /// <remarks>
    /// ISO 4217 three-letter currency code.
    /// </remarks>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 建单时生效的目录版本。
    /// </summary>
    /// <remarks>
    /// Catalog version effective at creation time.
    /// </remarks>
    public string CatalogVersion { get; set; } = string.Empty;

    /// <summary>
    /// 可支付截止时间（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Payable deadline (UTC Unix seconds).
    /// </remarks>
    public long ExpiresAt { get; set; }

    /// <summary>
    /// 订单最近更新时间（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Last order update time (UTC Unix seconds).
    /// </remarks>
    public long UpdatedAt { get; set; }

    /// <summary>
    /// 支付状态：pendingPayment、paid、closedUnpaid、latePaid。
    /// </summary>
    /// <remarks>
    /// Payment state: pendingPayment, paid, closedUnpaid or latePaid.
    /// </remarks>
    public string PaymentState { get; set; } = string.Empty;

    /// <summary>
    /// 履约状态：none、pending、inFlight、awaitingReceipt、granted、settled、review。
    /// </summary>
    /// <remarks>
    /// Delivery state: none, pending, inFlight, awaitingReceipt, granted, settled or review.
    /// </remarks>
    public string DeliveryState { get; set; } = string.Empty;

    /// <summary>
    /// 退款状态：none、requested、confirmed、reviewed。
    /// </summary>
    /// <remarks>
    /// Refund state: none, requested, confirmed or reviewed.
    /// </remarks>
    public string RefundState { get; set; } = string.Empty;

    /// <summary>
    /// 渠道支付载荷（不透明 JSON 对象），只在可支付的建单应答返回；查询与分页恒为 null。
    /// </summary>
    /// <remarks>
    /// Channel payment payload (opaque JSON object), returned only by payable create responses; always null in queries and pages.
    /// </remarks>
    public JsonElement? PayPayload { get; set; }

    /// <summary>
    /// 支付载荷有效期（UTC Unix 秒）；没有载荷时为 null。
    /// </summary>
    /// <remarks>
    /// Payment payload expiry (UTC Unix seconds); null when no payload exists.
    /// </remarks>
    public long? PayPayloadExpiresAt { get; set; }

    /// <summary>
    /// 游戏服持久回执编号；仅在可追溯到匹配回执时出现。
    /// </summary>
    /// <remarks>
    /// Persistent game-server receipt identifier; present only when a matching receipt is traceable.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReceiptId { get; set; }

    /// <summary>
    /// 游戏服回执携带的权益版本；仅在可追溯到匹配回执时出现。
    /// </summary>
    /// <remarks>
    /// Entitlement revision carried by the game-server receipt; present only when a matching receipt is traceable.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EntitlementRevision { get; set; }

    /// <summary>
    /// 建议下次查询的等待秒数；仅在服务端给出退避提示时出现。
    /// </summary>
    /// <remarks>
    /// Suggested wait in seconds before the next query; present only when the server gives a back-off hint.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RetryAfter { get; set; }
}
