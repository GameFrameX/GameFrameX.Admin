using GameFrameX.Client.Api.Services.Auth;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Client.Api.GameAccount.Dto;

/// <summary>
/// 账号重新激活
/// </summary>
public class GameAccountReactivateRequest : IPlayerIdentityRequest
{
    long IPlayerIdentityRequest.UserId => Id;

    /// <summary>
    /// 账号ID
    /// </summary>
    [Required(ErrorMessage = "账号ID不能为空")]
    public long Id { get; set; }
}