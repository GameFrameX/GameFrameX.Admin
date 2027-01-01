using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePlayerOrder.Dto;

/// <summary>玩家会话订单请求。交易环境由服务端根据角色的沙箱标记确定。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GamePlayerOrderSessionRequest
{
    public long PackageId { get; init; }
    public string Channel { get; init; } = string.Empty;
    public string PlayerId { get; init; } = string.Empty;
    public string AreaId { get; init; } = string.Empty;
    public string? OrderId { get; init; }
    public string? Cursor { get; init; }
    public GamePlayerOrderCreateRequest? Order { get; init; }
}