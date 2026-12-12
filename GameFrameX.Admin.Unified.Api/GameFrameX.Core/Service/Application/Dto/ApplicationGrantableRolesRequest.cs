using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 按目标应用查询可委派角色模板；服务端校验该应用的有效管理员身份。
/// </summary>
public class ApplicationGrantableRolesRequest
{
    /// <summary>
    /// 目标应用标识，与应用请求头无关；不存在或未授权的应用统一按不存在处理。
    /// </summary>
    [Required(ErrorMessage = "应用Id不能为空")]
    public long ApplicationId { get; set; }
}
