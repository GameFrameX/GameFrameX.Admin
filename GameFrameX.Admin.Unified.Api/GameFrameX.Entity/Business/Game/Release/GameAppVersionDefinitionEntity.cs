using GameFrameX.Entity.Base;
using GameFrameX.Foundation.Orm.Entity.Filter;

namespace GameFrameX.Entity.Business.Game.Release;

/// <summary>
/// 客户端程序版本号字典（应用作用域事实数据）。
/// </summary>
[SugarTable(null, "客户端程序版本配置表")]
[SugarIndex("idx_version_definition_name", nameof(ApplicationId), OrderByType.Asc, nameof(Name), OrderByType.Asc, true)]
[BusinessTable]
[IncrementTable]
public sealed class GameAppVersionDefinitionEntity : EntityBasic, ISelectFilter
{
    /// <summary>版本定义所属应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnDescription = "名称", Length = EntityStringLength.Length256)]
    public string Name { get; set; } = null!;

    /// <summary>
    /// 详细描述
    /// </summary>
    [SugarColumn(ColumnDescription = "详细描述", Length = EntityStringLength.Length1024)]
    public string Description { get; set; } = null!;
}