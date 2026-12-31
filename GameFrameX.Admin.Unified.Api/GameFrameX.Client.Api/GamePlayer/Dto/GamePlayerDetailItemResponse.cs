namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>单个角色详情；可空列原样输出 null，不补默认值。</summary>
public sealed record GamePlayerDetailItemResponse(
    string PlayerId,
    string Name,
    int? Level,
    int? State,
    uint? Avatar,
    uint? AvatarFrame,
    bool? Gender,
    int? CurrentLevelConfigId,
    string? CurrentExp,
    bool? IsSandbox,
    string LastLoginTime,
    string? OnlineTime);