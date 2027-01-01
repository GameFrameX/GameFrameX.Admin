using GameFrameX.Foundation.Json;
using System.Text.Json;

namespace GameFrameX.Core.Service.GameLoginConfiguration;

/// <summary>每个分包的配置与乐观并发标识。历史授权无附加配置时沿用原凭据来源。</summary>
public sealed class LoginConfigurationSnapshot
{
    public string Revision { get; set; } = string.Empty;
    public Dictionary<string, LoginConfigurationEntry> Entries { get; set; } = new();

    public static LoginConfigurationSnapshot Read(string? value)
    {
        return value == null ? new() :
            JsonHelper.Deserialize<LoginConfigurationSnapshot>(value, JsonSerializerOptions.Default) ?? throw new JsonException();
    }
}
