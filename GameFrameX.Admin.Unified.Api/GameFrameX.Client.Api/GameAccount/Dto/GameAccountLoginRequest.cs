using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GameAccount.Dto;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GameAccountLoginRequest
{
    /// <summary>省略时签发游戏会话，player-order 仅供已验签的微信支付身份授权。</summary>
    public string? Purpose { get; init; }
    public long PackageId { get; init; }
    public string Channel { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public JsonElement Credential { get; init; }
}
