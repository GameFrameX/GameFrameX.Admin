using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 在途订单的一页：快照时刻、按快照顺序排列的订单以及下一页游标。
/// </summary>
/// <remarks>
/// One page of in-flight orders: the snapshot time, the orders in snapshot order and the cursor of the next page.
/// </remarks>
public sealed record GamePlayerOrderPage
{
    /// <summary>
    /// 快照时刻（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Snapshot time (UTC Unix seconds).
    /// </remarks>
    public long AsOf { get; init; }

    /// <summary>
    /// 本页订单。
    /// </summary>
    /// <remarks>
    /// Orders of this page.
    /// </remarks>
    public IReadOnlyList<GamePlayerOrderEntity> Orders { get; init; } = Array.Empty<GamePlayerOrderEntity>();

    /// <summary>
    /// 下一页游标；最后一页为空。
    /// </summary>
    /// <remarks>
    /// Cursor of the next page; null on the last page.
    /// </remarks>
    public string? NextCursor { get; init; }
}
