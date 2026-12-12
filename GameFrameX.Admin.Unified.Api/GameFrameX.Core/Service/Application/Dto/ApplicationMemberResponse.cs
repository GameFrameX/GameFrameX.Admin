namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 应用成员。
/// </summary>
/// <remarks>
/// An application member.
/// </remarks>
public class ApplicationMemberResponse
{
    /// <summary>
    /// 后台账号Id。
    /// </summary>
    /// <remarks>
    /// Back-office account id.
    /// </remarks>
    public long UserId { get; set; }

    /// <summary>
    /// 登录账号。
    /// </summary>
    /// <remarks>
    /// Login account.
    /// </remarks>
    public string Account { get; set; } = null!;

    /// <summary>
    /// 真实姓名。
    /// </summary>
    /// <remarks>
    /// Real name.
    /// </remarks>
    public string RealName { get; set; } = null!;

    /// <summary>
    /// 在本应用持有的角色模板。
    /// </summary>
    /// <remarks>
    /// Role templates held in this application.
    /// </remarks>
    public List<ApplicationMemberRoleResponse> Roles { get; set; } = new();

    /// <summary>
    /// 最早一次授予时间，秒级时间戳。
    /// </summary>
    /// <remarks>
    /// Earliest grant time as a second-level timestamp.
    /// </remarks>
    public long CreatedTime { get; set; }
}
