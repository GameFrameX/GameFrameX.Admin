using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Service.Role.Dto;

/// <summary>
/// 更新角色入参。用途与应用管理员标识为可空：未传表示保持原值，显式传入才变更。
/// </summary>
/// <remarks>
/// Update role request. Usage and the application administrator flag are nullable: an absent value keeps the stored one and only an explicit value changes it.
/// <para>这样不认识“角色用途”的旧客户端编辑只读模板时不会把模板悄悄改回平台角色。</para>
/// </remarks>
public class UpdateRoleRequest
{
    /// <summary>
    /// 主键Id
    /// </summary>
    [Required(ErrorMessage = "Id不能为空")]
    public long Id { get; set; }

    /// <summary>
    /// 行版本号，用于乐观锁；未传时不做版本校验
    /// </summary>
    public long? RowVersion { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [Required(ErrorMessage = "角色名称不能为空")]
    public string Name { get; set; } = null!;

    /// <summary>
    /// 编码
    /// </summary>
    public string? Code { get; set; }

    /// <summary>
    /// 排序
    /// </summary>
    public int OrderNo { get; set; }

    /// <summary>
    /// 是否启用
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    public string? Remark { get; set; }

    /// <summary>
    /// 角色用途；未传保持原值。变更仅在角色尚未绑定账号或应用成员时允许
    /// </summary>
    public RoleUsageEnum? Usage { get; set; }

    /// <summary>
    /// 是否为应用管理员模板；未传保持原值。只对应用角色模板有意义
    /// </summary>
    public bool? IsApplicationAdministrator { get; set; }

    /// <summary>
    /// 菜单Id集合；未传或为空表示不改动已绑定的菜单
    /// </summary>
    public List<long>? MenuIdList { get; set; }
}
