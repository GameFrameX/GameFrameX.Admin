namespace GameFrameX.Client.Api.GamePlayer.Dto;

/// <summary>改名请求：身份只来自 Bearer 会话，正文只提供分包、渠道、角色与新名称。</summary>
public sealed record GamePlayerChangeNameRequest(long PackageId, string Channel, long PlayerId, string Name);
