using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 应用成员分页查询请求。
/// </summary>
/// <remarks>
/// Paged application member query request.
/// </remarks>
public class PageApplicationMemberRequest : BasePageRequest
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
    /// 按后台账号模糊过滤。
    /// </summary>
    /// <remarks>
    /// Fuzzy filter by back-office account.
    /// </remarks>
    public string? Account { get; set; }
}
