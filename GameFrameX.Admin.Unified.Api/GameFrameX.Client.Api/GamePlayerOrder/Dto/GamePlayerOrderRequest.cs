using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePlayerOrder.Dto;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class GamePlayerOrderRequest
{
    public long PackageId { get; init; }
    public string Channel { get; init; } = string.Empty;
    public string PlayerId { get; init; } = string.Empty;
    public string AreaId { get; init; } = string.Empty;
    public string? ExpectedEnvironment { get; init; }
    public string? OrderId { get; init; }
    public string? Cursor { get; init; }
    public GamePlayerOrderCreateRequest? Order { get; init; }
}
