using System.Text.Json;

namespace GameFrameX.Payment.Abstract;

/// <summary>渠道配置允许字段大小写差异，保留数字枚举和严格的 JSON 语法。</summary>
public static class PaymentConfigurationJson
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    static PaymentConfigurationJson()
    {
        Options.MakeReadOnly(true);
    }
}
