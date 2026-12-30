using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GameAccount.Dto;

public sealed class GameAccountLoginResponse
{
    public string AccountId { get; init; } = string.Empty;
    public string AccessToken { get; init; } = string.Empty;
    public long ExpireTime { get; init; }
    public string ApplicationId { get; init; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SessionKeyId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SessionKeySecret { get; init; }

    public override string ToString()
    {
        return nameof(GameAccountLoginResponse);
    }
}
