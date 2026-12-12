namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 应用成员分页结果。
/// </summary>
/// <remarks>
/// Paged application member result.
/// </remarks>
public class ApplicationMemberPageResponse
{
    /// <summary>
    /// 当前页成员。
    /// </summary>
    /// <remarks>
    /// Members of the current page.
    /// </remarks>
    public List<ApplicationMemberResponse> Items { get; set; } = new();

    /// <summary>
    /// 成员总数。
    /// </summary>
    /// <remarks>
    /// Total number of members.
    /// </remarks>
    public int Total { get; set; }

    /// <summary>
    /// 页码，从1开始。
    /// </summary>
    /// <remarks>
    /// Page number, starting from 1.
    /// </remarks>
    public int Page { get; set; }

    /// <summary>
    /// 每页记录数。
    /// </summary>
    /// <remarks>
    /// Records per page.
    /// </remarks>
    public int PageSize { get; set; }
}
