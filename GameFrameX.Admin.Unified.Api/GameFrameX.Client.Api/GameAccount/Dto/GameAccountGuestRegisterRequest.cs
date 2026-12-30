using System.Text.Json.Serialization;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Client.Api.GameAccount.Dto;

/// <summary>
/// 游戏账号增加输入参数
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GameAccountGuestRegisterRequest
{
    /// <summary>
    /// 账号
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    public string UserName { get; set; } = null!;

    /// <summary>
    /// 密码
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    public string Password { get; set; } = null!;

    /// <summary>
    /// 登录分包，必须大于 0 且属于已验签应用；登录后写入会话绑定，之后的支付请求必须携带同一分包
    /// </summary>
    public long PackageId { get; set; }
}