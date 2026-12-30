namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>角色登录成功响应的 data，Token 只交给游戏服握手。</summary>
public sealed record GamePlayerLoginResponse(string AccountId, string AreaId, string PlayerId, string Token);
