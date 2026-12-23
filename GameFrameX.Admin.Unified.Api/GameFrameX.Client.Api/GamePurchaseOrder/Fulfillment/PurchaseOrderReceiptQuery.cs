using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 回执查询请求体：只读，按原单与意图键核对游戏服的持久回执。
/// </summary>
/// <remarks>
/// Receipt query body: read-only, verifies the game-server persistent receipt by the original order and intent key.
/// </remarks>
public sealed class PurchaseOrderReceiptQuery
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>应用主键（十进制字符串）。</summary>
    /// <remarks>Application primary key as a decimal string.</remarks>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>区服主键（十进制字符串）。</summary>
    /// <remarks>Area primary key as a decimal string.</remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>交易环境。</summary>
    /// <remarks>Trade environment.</remarks>
    public string Env { get; set; } = string.Empty;

    /// <summary>公开单号。</summary>
    /// <remarks>Public order identifier.</remarks>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>待发意图键。</summary>
    /// <remarks>Delivery intent key.</remarks>
    public string FulfillmentKey { get; set; } = string.Empty;
}
