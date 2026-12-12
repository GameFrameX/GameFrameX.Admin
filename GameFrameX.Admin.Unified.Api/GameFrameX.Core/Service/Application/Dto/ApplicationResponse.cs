namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 应用信息。
/// </summary>
/// <remarks>
/// Application information.
/// </remarks>
public class ApplicationResponse
{
    /// <summary>
    /// 应用Id。
    /// </summary>
    /// <remarks>
    /// Application id.
    /// </remarks>
    public long Id { get; set; }

    /// <summary>
    /// 应用名称。
    /// </summary>
    /// <remarks>
    /// Application name.
    /// </remarks>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 应用编码。
    /// </summary>
    /// <remarks>
    /// Application code.
    /// </remarks>
    public string Code { get; set; } = null!;

    /// <summary>
    /// 乐观锁版本。
    /// </summary>
    /// <remarks>
    /// Optimistic lock version.
    /// </remarks>
    public long RowVersion { get; set; }

    /// <summary>
    /// 创建时间，秒级时间戳。
    /// </summary>
    /// <remarks>
    /// Creation time as a second-level timestamp.
    /// </remarks>
    public long CreatedTime { get; set; }

    /// <summary>
    /// 是否启用。
    /// </summary>
    /// <remarks>
    /// Whether the application is enabled.
    /// </remarks>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// 备注。
    /// </summary>
    /// <remarks>
    /// Remark.
    /// </remarks>
    public string? Remark { get; set; }
}
