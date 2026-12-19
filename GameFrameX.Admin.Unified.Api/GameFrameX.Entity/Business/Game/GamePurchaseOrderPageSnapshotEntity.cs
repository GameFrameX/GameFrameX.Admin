using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家在途订单分页的服务端快照。首页把当时的成员清单持久化，后续页只按该清单切片，翻页期间的新增或状态变化不会造成串页。
/// </summary>
/// <remarks>
/// Server-side snapshot for paging a player's in-flight orders. The first page persists the member list at that moment;
/// later pages only slice that list, so additions or state changes between pages never shift pages.
/// </remarks>
[SugarTable(null, "玩家直连在途订单分页快照")]
[BusinessTable]
[SugarIndex("idx_game_purchase_order_page_snapshot_expire", nameof(ExpiresAt), OrderByType.Asc)]
public sealed class GamePurchaseOrderPageSnapshotEntity : EntityBasic
{
    /// <summary>
    /// 快照所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the snapshot.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 快照建立时的交易环境。
    /// </summary>
    /// <remarks>
    /// Trade environment when the snapshot was built.
    /// </remarks>
    [SugarColumn(ColumnDescription = "交易环境", Length = EntityStringLength.Length256)]
    public string Environment { get; set; } = null!;

    /// <summary>
    /// 请求分页的账号。
    /// </summary>
    /// <remarks>
    /// Account that requested the page.
    /// </remarks>
    [SugarColumn(ColumnDescription = "所属账号", Length = EntityStringLength.Length256)]
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 请求分页的角色。
    /// </summary>
    /// <remarks>
    /// Role that requested the page.
    /// </remarks>
    [SugarColumn(ColumnDescription = "玩家ID", Length = EntityStringLength.Length256)]
    public string PlayerId { get; set; } = null!;

    /// <summary>
    /// 请求分页的区服。
    /// </summary>
    /// <remarks>
    /// Area that requested the page.
    /// </remarks>
    [SugarColumn(ColumnDescription = "区服Id", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 快照建立时刻（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Snapshot build time (UTC Unix seconds).
    /// </remarks>
    [SugarColumn(ColumnDescription = "快照时刻", DefaultValue = "0")]
    public long AsOf { get; set; }

    /// <summary>
    /// 成员订单的内部主键 JSON 数组，按返回顺序排列。
    /// </summary>
    /// <remarks>
    /// JSON array of member order internal primary keys in return order.
    /// </remarks>
    [SugarColumn(ColumnDescription = "成员订单", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string MemberOrderIds { get; set; } = null!;

    /// <summary>
    /// 快照过期时间（UTC Unix 秒）；过期后游标失效并清理快照。
    /// </summary>
    /// <remarks>
    /// Snapshot expiry (UTC Unix seconds); the cursor becomes invalid afterwards and the snapshot is removed.
    /// </remarks>
    [SugarColumn(ColumnDescription = "过期时间", DefaultValue = "0")]
    public long ExpiresAt { get; set; }
}
