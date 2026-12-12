namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 账号在单个应用内持有的角色模板。
/// </summary>
/// <remarks>
/// A role template an account holds within a single application.
/// </remarks>
public sealed class ApplicationMemberRole
{
    /// <summary>
    /// 角色模板Id。
    /// </summary>
    /// <remarks>
    /// Role template id.
    /// </remarks>
    public long RoleId { get; set; }

    /// <summary>
    /// 是否为应用管理员模板。
    /// </summary>
    /// <remarks>
    /// Whether this is an application administrator template.
    /// </remarks>
    public bool IsApplicationAdministrator { get; set; }
}
