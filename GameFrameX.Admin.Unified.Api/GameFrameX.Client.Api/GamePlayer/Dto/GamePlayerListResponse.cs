namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>角色列表成功响应的 data。</summary>
public sealed record GamePlayerListResponse(string AccountId, string AreaId, string[] PlayerIds);
