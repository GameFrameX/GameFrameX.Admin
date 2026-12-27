using System.Text.Json;
using System.Text.Json.Serialization;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Client.Api.GameOrder.Dto;

/// <summary>
/// 玩家直连订单的只读快照，以单一订单状态反映支付、发货与退款进展。
/// </summary>
/// <remarks>
/// Read-only snapshot of a player-direct purchase order; a single order status reflects payment, delivery and refund progress.
/// </remarks>
public class PurchaseOrderSnapshotResponse
{
    /// <summary>
    /// 公开且稳定的单号（不透明字符串）。
    /// </summary>
    /// <remarks>
    /// Public and stable order identifier (opaque string).
    /// </remarks>
    public string OrderId { get; set; } = string.Empty;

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
    /// 订单状态：1 未付款、2 未发货（渠道已确认付款，等待游戏服回执）、3 已发货、4 发起退款、7 已退款、9 已作废。
    /// </summary>
    /// <remarks>
    /// Order status: 1 Unpaid, 2 NotShipped (payment confirmed, awaiting the game-server receipt), 3 Shipped, 4 InitiateRefund, 7 Refunded, 9 Voided.
    /// </remarks>
    public OrderStatusEnum Status { get; set; }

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
