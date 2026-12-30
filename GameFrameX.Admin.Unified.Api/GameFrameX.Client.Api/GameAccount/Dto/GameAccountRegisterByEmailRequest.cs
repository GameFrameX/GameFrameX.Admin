using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GameAccount.Dto;

/// <summary>邮箱注册仅接受收件地址、密码、注册验证码和分包。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GameAccountRegisterByEmailRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = null!;

    [Required]
    public string Password { get; set; } = null!;

    [Required, RegularExpression("^[0-9]{6}$")]
    public string Code { get; set; } = null!;

    public long PackageId { get; set; }
}
