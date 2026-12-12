using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Service.Role.Dto;

/// <summary>
/// 角色列表输出参数
/// </summary>
public class RoleResponse
{
    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 编码
    /// </summary>
    public string Code { get; set; } = null!;

    /// <summary>
    /// 角色用途。平台角色只绑定全局操作；应用角色模板只能经目标应用的成员关系生效，本身不授予任何业务访问
    /// </summary>
    public RoleUsageEnum Usage { get; set; }

    /// <summary>
    /// 是否为应用管理员模板。持有该模板的成员可以在所属应用内管理成员并执行全部应用内动作；平台角色恒为 false
    /// </summary>
    public bool IsApplicationAdministrator { get; set; }
}
