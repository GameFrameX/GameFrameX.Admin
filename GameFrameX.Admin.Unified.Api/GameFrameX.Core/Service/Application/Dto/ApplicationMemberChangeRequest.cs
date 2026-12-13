using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 指定应用内的成员授权请求（授予与撤销共用）。
/// </summary>
/// <remarks>
/// Membership grant request within one application, shared by grant and revoke.
/// </remarks>
public class ApplicationMemberChangeRequest
{
    /// <summary>
    /// 目标应用Id。
    /// </summary>
    /// <remarks>
    /// Target application id.
    /// </remarks>
    [Required(ErrorMessage = "应用Id不能为空")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 被授权的后台账号Id。
    /// </summary>
    /// <remarks>
    /// Id of the back-office account being granted.
    /// </remarks>
    [Required(ErrorMessage = "后台账号Id不能为空")]
    public long UserId { get; set; }

    /// <summary>
    /// 应用角色模板 Id 均须为正数，重复项按一个角色处理。必须显式传入集合。授予至少指定一个角色；仅显式空数组表示撤销全部。
    /// </summary>
    /// <remarks>
    /// Application role template ids.
    /// </remarks>
    [Required(ErrorMessage = "必须指定角色集合")]
    public List<long>? RoleIds { get; set; }
}
