using System.ComponentModel;

namespace GameFrameX.Entity.Enum;

/// <summary>
/// 角色用途枚举。
/// </summary>
/// <remarks>
/// Role usage enum.
/// </remarks>
[Description("角色用途")]
[AdminEnum]
public enum RoleUsageEnum
{
    /// <summary>
    /// 平台角色：仅能绑定全局操作，经账号的平台角色绑定生效，不产生任何应用数据可见性。
    /// </summary>
    /// <remarks>
    /// Platform role: only global actions can be bound; takes effect through the account's platform role binding and grants no application data visibility.
    /// </remarks>
    Platform = 0,

    /// <summary>
    /// 应用角色模板：可绑定应用内动作，必须经目标应用的显式成员关系才生效。
    /// </summary>
    /// <remarks>
    /// Application role template: application actions can be bound; only takes effect through an explicit membership of the target application.
    /// </remarks>
    ApplicationTemplate = 1,
}
