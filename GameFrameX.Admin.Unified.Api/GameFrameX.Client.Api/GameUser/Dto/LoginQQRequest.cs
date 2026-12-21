using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Client.Api.GameUser.Dto;

/// <summary>
/// QQ账号登录输入参数
/// </summary>
public class LoginQQRequest
{
    /// <summary>
    /// QQ账号ID
    /// </summary>
    [Required(ErrorMessage = "QQ账号ID不能为空")]
    public string QQId { get; set; } = null!;

    /// <summary>
    /// QQ账号邮箱
    /// </summary>
    public string QQEmail { get; set; } = null!;

    /// <summary>
    /// QQ账号名称
    /// </summary>
    public string QQName { get; set; } = null!;

    /// <summary>
    /// 登录分包，必须大于 0 且属于已验签应用；登录后写入会话绑定，之后的支付请求必须携带同一分包
    /// </summary>
    public long PackageId { get; set; }
}