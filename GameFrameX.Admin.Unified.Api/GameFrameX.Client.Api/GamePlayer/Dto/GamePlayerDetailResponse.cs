namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>角色详情成功响应的 data（Get 与 ChangeName 共用）：本人固定区服内的可登录角色，long 一律十进制字符串。</summary>
public sealed record GamePlayerDetailResponse(string AccountId, string AreaId, GamePlayerDetailItemResponse[] Players);
