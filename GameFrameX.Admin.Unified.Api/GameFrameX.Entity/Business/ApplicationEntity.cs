using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Entity.Business;

/// <summary>
/// 应用表。应用是后台业务数据的访问边界，区服与分包分别只归属一个应用。
/// </summary>
/// <remarks>
/// Application table. An application is the access boundary of business data; every area and package belongs to exactly one application.
/// </remarks>
[SugarTable(null, "应用表")]
[SugarIndex("ux_application_code", nameof(Code), OrderByType.Asc, true)]
[BusinessTable]
[IncrementTable]
public class ApplicationEntity : EntityBase
{
    /// <summary>
    /// 应用名称。
    /// </summary>
    /// <remarks>
    /// Application name.
    /// </remarks>
    [SugarColumn(ColumnDescription = "名称", Length = EntityStringLength.Length256)]
    public virtual string Name { get; set; } = string.Empty;

    /// <summary>
    /// 应用编码，全系统唯一。
    /// </summary>
    /// <remarks>
    /// Application code, unique across the system.
    /// </remarks>
    [SugarColumn(ColumnDescription = "编码", Length = EntityStringLength.Length256)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 备注。
    /// </summary>
    /// <remarks>
    /// Remark.
    /// </remarks>
    [SugarColumn(ColumnDescription = "备注", Length = EntityStringLength.Length256)]
    public string? Remark { get; set; }
}
