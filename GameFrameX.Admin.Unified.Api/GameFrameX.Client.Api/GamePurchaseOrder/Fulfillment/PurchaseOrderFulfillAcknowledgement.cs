using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 游戏服应答（通知 ACK 与回执查询共用）：只有 code 0/1 且字段匹配才是可结算的持久回执。
/// </summary>
/// <remarks>
/// Game-server response (shared by notification ACK and receipt query): only code 0/1 with matching fields is a settable persistent receipt.
/// </remarks>
public sealed class PurchaseOrderFulfillAcknowledgement
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; }

    /// <summary>应答码。</summary>
    /// <remarks>Response code.</remarks>
    public int Code { get; set; } = -1;

    /// <summary>应答的意图键。</summary>
    /// <remarks>Intent key of the response.</remarks>
    public string? FulfillmentKey { get; set; }

    /// <summary>应答的公开单号。</summary>
    /// <remarks>Public order identifier of the response.</remarks>
    public string? OrderId { get; set; }

    /// <summary>是否已持久授予。</summary>
    /// <remarks>Whether the grant was persisted.</remarks>
    public bool? Granted { get; set; }

    /// <summary>是否终局。</summary>
    /// <remarks>Whether the result is final.</remarks>
    public bool? Final { get; set; }

    /// <summary>持久回执编号。</summary>
    /// <remarks>Persistent receipt identifier.</remarks>
    public string? ReceiptId { get; set; }

    /// <summary>权益版本。</summary>
    /// <remarks>Entitlement revision.</remarks>
    public string? EntitlementRevision { get; set; }

    /// <summary>回执核对过的发放规格摘要。</summary>
    /// <remarks>Grant specification digest verified by the receipt.</remarks>
    public string? GrantDigest { get; set; }

    /// <summary>游戏服提交时间（UTC Unix 秒）。</summary>
    /// <remarks>Game-server commit time (UTC Unix seconds).</remarks>
    public long? CommittedAt { get; set; }

    /// <summary>可选说明。</summary>
    /// <remarks>Optional message.</remarks>
    public string? Message { get; set; }
}
