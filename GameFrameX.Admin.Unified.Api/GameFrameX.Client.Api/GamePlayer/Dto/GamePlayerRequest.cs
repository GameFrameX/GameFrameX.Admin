namespace GameFrameX.Client.Api.GamePlayer.Dto;

public sealed record GamePlayerRequest(long PackageId, string Channel, long? PlayerId);
