using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>
/// 玩家直连精确查单请求。只按公开单号查询本人当前应用、环境、角色、区服的订单，不按商品找最近一单。
/// </summary>
/// <remarks>
/// Player-direct exact order query request. Queries only by public order identifier within the caller's own application,
/// environment, role and area; never falls back to the latest order of a product.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class QueryPurchaseOrderRequest : PurchasePlayerRequest
{
    /// <summary>
    /// 契约协议版本，当前为 <c>"1"</c>。
    /// </summary>
    /// <remarks>
    /// Contract protocol version, currently <c>"1"</c>.
    /// </remarks>
    public string ProtocolVersion { get; set; } = string.Empty;

    /// <summary>
    /// 当前区服的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the current area.
    /// </remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>
    /// 要查询的公开单号（不透明字符串，不转换为数值）。
    /// </summary>
    /// <remarks>
    /// Public order identifier to query (opaque string, never converted to a number).
    /// </remarks>
    public string OrderId { get; set; } = string.Empty;
}
