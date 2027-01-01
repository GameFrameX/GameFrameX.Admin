using System.Text.Json;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Serialization;

/// <summary>外部消息保留 Foundation 的空值、枚举和数字规则，仅调整字段命名。</summary>
public static class WebHookJsonOptions
{
    public static readonly JsonSerializerOptions SnakeCase = Create(JsonNamingPolicy.SnakeCaseLower);
    public static readonly JsonSerializerOptions CamelCase = Create(JsonNamingPolicy.CamelCase);

    private static JsonSerializerOptions Create(JsonNamingPolicy namingPolicy)
    {
        var options = JsonHelper.CreateDefaultOptions();
        options.PropertyNamingPolicy = namingPolicy;
        return HostJsonContract.MakeReadOnly(options);
    }
}
