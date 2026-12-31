using System.ComponentModel.DataAnnotations;
using GameFrameX.Core.BaseInputOutput;

namespace GameFrameX.Client.Api.GameAccount.Dto;

/// <summary>
/// 注册或重置密码的验证码发送请求
/// </summary>
public class GameAccountEmailCodeRequest : BaseAddRequest
{
    public long? PackageId { get; set; }

    /// <summary>
    /// 邮件地址
    /// </summary>
    [Required]
    [EmailAddress]
    public string Email { get; set; } = null!;

    /// <summary>
    /// 语言
    /// </summary>
    [Required]
    public string Language { get; set; } = null!;
}