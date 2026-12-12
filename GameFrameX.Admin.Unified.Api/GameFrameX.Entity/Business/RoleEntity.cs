using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Entity.Business;

/// <summary>
/// 系统角色表
/// </summary>
[SugarTable(null, "角色表")]
[BusinessTable]
[IncrementTable]
public class RoleEntity : EntityBase
{
    /// <summary>
    /// 角色用途。平台角色只能绑定全局操作；应用角色模板只能绑定应用内动作，并经目标应用的成员关系生效。
    /// </summary>
    /// <remarks>
    /// Role usage. A platform role can only bind global actions; an application role template can only bind in-application actions and takes effect through a membership of the target application.
    /// </remarks>
    [SugarColumn(ColumnDescription = "角色用途", DefaultValue = "0")]
    public RoleUsageEnum Usage { get; set; } = RoleUsageEnum.Platform;

    /// <summary>
    /// 是否为应用管理员模板。持有该模板的成员可以在所属应用内管理成员并执行全部应用内动作。
    /// </summary>
    /// <remarks>
    /// Whether this is an application administrator template. A member holding it can manage members and perform every in-application action of that application.
    /// </remarks>
    [SugarColumn(ColumnDescription = "是否应用管理员模板", DefaultValue = "false")]
    public bool IsApplicationAdministrator { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnDescription = "名称", Length = EntityStringLength.Length256)]
    public virtual string Name { get; set; } = string.Empty;

    /// <summary>
    /// 编码
    /// </summary>
    [SugarColumn(ColumnDescription = "编码", Length = EntityStringLength.Length256)]
    public string? Code { get; set; }

    /// <summary>
    /// 排序
    /// </summary>
    [SugarColumn(ColumnDescription = "排序", DefaultValue = "0")]
    public int OrderNo { get; set; } = 100;

    /// <summary>
    /// 数据范围（1全部数据 2本部门及以下数据 3本部门数据 4仅本人数据 5自定义数据）
    /// </summary>
    [SugarColumn(ColumnDescription = "数据范围", DefaultValue = "0")]
    public DataScopeEnum DataScope { get; set; } = DataScopeEnum.Self;

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnDescription = "备注", Length = EntityStringLength.Length256)]
    public string? Remark { get; set; }
}