namespace GameFrameX.Client.Api.GamePlayerOrder.Dto;

/// <summary>
/// 玩家直连在途订单的一页。成员来自服务端快照，项内状态取当前最新事实。
/// </summary>
/// <remarks>
/// One page of a player's in-flight purchase orders. Members come from the server snapshot while item states reflect the latest facts.
/// </remarks>
public sealed class GamePlayerOrderListPendingResponse
{
    /// <summary>
    /// 快照建立时刻（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Snapshot build time (UTC Unix seconds).
    /// </remarks>
    public long AsOf { get; set; }

    /// <summary>
    /// 本页订单快照，不含支付载荷。
    /// </summary>
    /// <remarks>
    /// Order snapshots of this page; payment payloads are never included.
    /// </remarks>
    public IReadOnlyList<GamePlayerOrderQueryResponse> Items { get; set; } = Array.Empty<GamePlayerOrderQueryResponse>();

    /// <summary>
    /// 下一页游标；最后一页为 null。
    /// </summary>
    /// <remarks>
    /// Cursor of the next page; null on the last page.
    /// </remarks>
    public string? NextCursor { get; set; }
}
