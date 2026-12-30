namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>角色注册成功响应的 data。</summary>
public sealed record GamePlayerRegistrationResponse(string AccountId, string AreaId, string PlayerId);
