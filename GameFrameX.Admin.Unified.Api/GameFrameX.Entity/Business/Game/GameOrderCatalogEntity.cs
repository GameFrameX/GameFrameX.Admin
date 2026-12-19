using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的权威商品目录版本。同一应用的同一目录版本只能发布一次，正文与摘要不可变；停售只改状态，不改正文。
/// </summary>
/// <remarks>
/// Authoritative catalog version for player-direct purchase orders. A catalog version of an application is published once;
/// its content and digest are immutable. Disabling only changes the status and never the content.
/// </remarks>
[SugarTable(null, "玩家直连订单商品目录")]
[BusinessTable]
[SugarIndex("ux_game_order_catalog_version", nameof(ApplicationId), OrderByType.Asc, nameof(CatalogVersion), OrderByType.Asc, true)]
public sealed class GameOrderCatalogEntity : EntityBasic
{
    /// <summary>
    /// 目录所属应用。
    /// </summary>
    /// <remarks>
    /// Application that owns the catalog.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 目录版本标识，与客户端建单请求携带的目录版本逐字比较。
    /// </summary>
    /// <remarks>
    /// Catalog version identifier, compared verbatim with the catalog version carried by the client create request.
    /// </remarks>
    [SugarColumn(ColumnDescription = "目录版本", Length = EntityStringLength.Length256)]
    public string CatalogVersion { get; set; } = null!;

    /// <summary>
    /// 商品清单规范化后的 SHA-256 十六进制摘要，供发布两端核对同一版本。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the canonical item list, used by both sides to verify the same version.
    /// </remarks>
    [SugarColumn(ColumnDescription = "目录摘要", Length = EntityStringLength.Length256)]
    public string Digest { get; set; } = null!;

    /// <summary>
    /// 发布时的目录 JSON 原文。
    /// </summary>
    /// <remarks>
    /// Raw catalog JSON at publish time.
    /// </remarks>
    [SugarColumn(ColumnDescription = "目录正文", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string Content { get; set; } = null!;

    /// <summary>
    /// 目录状态：<c>enabled</c> 可售，<c>disabled</c> 停止新售但历史订单仍可查询。
    /// </summary>
    /// <remarks>
    /// Catalog status: <c>enabled</c> allows new sales; <c>disabled</c> stops new sales while historical orders stay queryable.
    /// </remarks>
    [SugarColumn(ColumnDescription = "目录状态", Length = EntityStringLength.Length256)]
    public string Status { get; set; } = null!;
}
