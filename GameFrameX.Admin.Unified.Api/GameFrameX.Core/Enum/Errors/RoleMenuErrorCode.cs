namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 角色与菜单错误码（段 301，见 <see cref="ErrorSegmentRegistry"/>；C265 自旧 D 码体系平移）。
/// </summary>
[ErrorSegment(301, "RoleMenu", "Admin 角色与菜单")]
public enum RoleMenuErrorCode
{
    /// <summary>
    /// 禁止删除系统管理员角色
    /// </summary>
    [ErrorText("禁止删除系统管理员角色", "Deleting the system administrator role is forbidden")]
    DeleteSystemAdminRoleForbidden = 30100001,

    /// <summary>
    /// 菜单已存在
    /// </summary>
    [ErrorText("菜单已存在", "Menu already exists")]
    MenuAlreadyExists = 30100002,

    /// <summary>
    /// 权限标识格式为空
    /// </summary>
    [ErrorText("权限标识格式为空", "Permission code is empty")]
    PermissionCodeEmpty = 30100003,

    /// <summary>
    /// 禁止本节点与父节点相同
    /// </summary>
    [ErrorText("禁止本节点与父节点相同", "A node cannot be its own parent")]
    NodeEqualsParentForbidden = 30100004,

    /// <summary>
    /// 路由名称重复
    /// </summary>
    [ErrorText("路由名称重复", "Route name is duplicated")]
    RouteNameDuplicate = 30100005,

    /// <summary>
    /// 角色已被应用成员使用，不能删除
    /// </summary>
    [ErrorText("角色已被应用成员使用，请先撤销相关成员授权", "The role is held by application members; revoke those memberships first")]
    RoleHeldByApplicationMember = 30100006,

    /// <summary>
    /// 角色已绑定账号或应用成员，不能变更用途
    /// </summary>
    [ErrorText("角色已绑定账号或应用成员，不能变更用途", "A role bound to accounts or application members cannot change its usage")]
    RoleBoundUsageImmutable = 30100007,

    /// <summary>
    /// 禁止删除内置应用管理员角色模板
    /// </summary>
    [ErrorText("禁止删除内置应用管理员角色模板", "Deleting the built-in application administrator role template is forbidden")]
    DeleteBuiltInApplicationAdministratorRoleForbidden = 30100008,

    /// <summary>
    /// 管理员模板仍承载应用成员，须先替换管理员并撤销旧模板成员后再降级或停用。
    /// </summary>
    [ErrorText("管理员模板仍被应用成员使用，请先为各应用授予替代管理员并撤销旧模板成员，再取消管理员标识或停用", "The administrator template is held by application members; grant replacement administrators in each application and revoke the old template memberships before downgrading or disabling it")]
    ApplicationAdministratorTemplateHeld = 30100009,
}