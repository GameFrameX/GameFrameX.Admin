using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>
/// 玩家直连恢复在途订单的分页请求。每次只取一页；首页省略游标，后续页回传上一页的 nextCursor。
/// </summary>
/// <remarks>
/// Paging request to recover a player's in-flight purchase orders. Each call fetches one page; the first page omits the cursor
/// and later pages pass back the previous <c>nextCursor</c>.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ListPendingPurchaseOrdersRequest : PurchasePlayerRequest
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
    /// 上一页返回的不透明游标；首页省略。游标绑定快照与作用域，切账号或切区后必须从首页重取。
    /// </summary>
    /// <remarks>
    /// Opaque cursor returned by the previous page; omitted on the first page. The cursor is bound to the snapshot and scope,
    /// so switching account or area requires restarting from the first page.
    /// </remarks>
    public string? Cursor { get; set; }

    /// <summary>
    /// 页长，范围 1 到 100；省略时取服务端默认 20。
    /// </summary>
    /// <remarks>
    /// Page size between 1 and 100; defaults to the server default of 20 when omitted.
    /// </remarks>
    public int? Limit { get; set; }
}
