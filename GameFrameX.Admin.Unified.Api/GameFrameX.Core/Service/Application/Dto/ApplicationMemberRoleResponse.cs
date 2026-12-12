namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 应用成员持有的角色模板。
/// </summary>
/// <remarks>
/// A role template held by an application member.
/// </remarks>
public class ApplicationMemberRoleResponse
{
    /// <summary>
    /// 角色模板Id。
    /// </summary>
    /// <remarks>
    /// Role template id.
    /// </remarks>
    public long Id { get; set; }

    /// <summary>
    /// 角色模板名称。
    /// </summary>
    /// <remarks>
    /// Role template name.
    /// </remarks>
    public string Name { get; set; } = null!;
}
