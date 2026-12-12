using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 创建应用请求。
/// </summary>
/// <remarks>
/// Create application request.
/// </remarks>
public class AddApplicationRequest
{
    /// <summary>
    /// 应用名称。
    /// </summary>
    /// <remarks>
    /// Application name.
    /// </remarks>
    [Required(ErrorMessage = "应用名称不能为空")]
    public string Name { get; set; } = null!;

    /// <summary>
    /// 应用编码，全系统唯一。
    /// </summary>
    /// <remarks>
    /// Application code, unique across the system.
    /// </remarks>
    [Required(ErrorMessage = "应用编码不能为空")]
    public string Code { get; set; } = null!;

    /// <summary>
    /// 备注。
    /// </summary>
    /// <remarks>
    /// Remark.
    /// </remarks>
    public string? Remark { get; set; }

    /// <summary>
    /// 新建应用的Id，由服务端回填，不接受入参。
    /// </summary>
    /// <remarks>
    /// Id of the created application; populated by the server and never taken from input.
    /// </remarks>
    public long Id { get; set; }
}
