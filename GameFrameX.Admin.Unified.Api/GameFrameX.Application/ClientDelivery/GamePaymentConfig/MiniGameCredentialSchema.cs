using System.Text.Json;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig;

/// <summary>直连小游戏使用独立的支付载荷提供器，表单只暴露凭据字段，归属和环境取自配置槽位。</summary>
internal static class MiniGameCredentialSchema
{
    internal const string Channel = "wechatminigame";
    internal const string Label = "微信小游戏";

    private static PaymentConfigField Field(string key, string type = "text", object? initial = null)
    {
        return new PaymentConfigField { Key = key, Label = key, Required = type != "bool", Type = type, Default = initial ?? "", Help = "", Options = new List<PaymentConfigOption>() };
    }

    internal static PaymentConfigSchema Build()
    {
        return new PaymentConfigSchema
        {
            Channel = Channel, Label = Label,
            Fields = new List<PaymentConfigField>
            {
                Field("AppId"), Field("AppSecret", "secret"), Field("OfferId"), Field("ZoneId"), // c406-keep（C424 D10 微信小游戏原生 AppId 凭据字段名）
                Field("AppKey", "secret"), Field("Platform", "text", "android"),
                Field("MessagePushToken", "secret"), Field("MessagePushEncodingAesKey", "secret"),
                Field("RequirePurchaseEnvelope", "bool", false), Field("EnableOrderLookup", "bool", true)
            }
        };
    }

    internal static void Validate(string json)
    {
        using (var doc = JsonDocument.Parse(json))
        {
            var fields = Build().Fields.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (!fields.Remove(property.Name, out var field) ||
                    (field.Type == "bool" ? property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) : property.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.Value.GetString())))
                {
                    throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
                }
            }

            if (fields.Values.Any(f => f.Required))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
        }
    }
}