using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 一次履约请求的结果：传输是否成功、HTTP 状态、解析出的应答与错误说明。
/// </summary>
/// <remarks>
/// Result of one fulfillment request: transport success, HTTP status, parsed response and error text.
/// </remarks>
public sealed record PurchaseOrderFulfillResponse
{
    /// <summary>传输是否成功收到可解析的 HTTP 应答。</summary>
    /// <remarks>Whether a parsable HTTP response was received.</remarks>
    public bool TransportSucceeded { get; init; }

    /// <summary>HTTP 状态码；传输失败为 null。</summary>
    /// <remarks>HTTP status code; null when transport failed.</remarks>
    public int? HttpStatus { get; init; }

    /// <summary>解析出的游戏服应答；不可解析为 null。</summary>
    /// <remarks>Parsed game-server response; null when unparsable.</remarks>
    public PurchaseOrderFulfillAcknowledgement? Ack { get; init; }

    /// <summary>应答原文。</summary>
    /// <remarks>Raw response body.</remarks>
    public string? RawBody { get; init; }

    /// <summary>错误说明。</summary>
    /// <remarks>Error description.</remarks>
    public string? Error { get; init; }
}

