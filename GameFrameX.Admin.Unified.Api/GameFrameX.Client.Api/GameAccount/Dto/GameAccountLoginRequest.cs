using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GameAccount.Dto;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GameAccountLoginRequest
{
    public long PackageId { get; init; }
    public string Channel { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public JsonElement Credential { get; init; }
}
