using System.Text.Json;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig;

/// <summary>直连小游戏使用独立的支付载荷提供器，表单只暴露凭据字段，归属和环境取自配置槽位。</summary>
internal static class MiniGameCredentialSchema
{
    internal const string Channel = "wechatminigame";
    internal const string Label = "微信小游戏";
    private static PaymentConfigField Field(string key, string type = "text", object? initial = null) =>
        new() { Key = key, Label = key, Required = type != "bool", Type = type, Default = initial ?? "", Help = "", Options = new() };

    internal static PaymentConfigSchema Build() => new()
    {
        Channel = Channel, Label = Label,
        Fields = new()
        {
            Field("AppId"), Field("AppSecret", "secret"), Field("OfferId"), Field("ZoneId"),
            Field("AppKey", "secret"), Field("Platform", "text", "android"),
            Field("MessagePushToken", "secret"), Field("MessagePushEncodingAesKey", "secret"),
            Field("RequirePurchaseEnvelope", "bool", false), Field("EnableOrderLookup", "bool", true)
        }
    };

    internal static void Validate(string json)
    {
        using (var doc = JsonDocument.Parse(json))
        {
            var fields = Build().Fields.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (!fields.Remove(property.Name, out var field) ||
                    (field.Type == "bool" ? property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) :
                        property.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.Value.GetString())))
                    { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "小游戏凭据含有未知、重复或格式错误的字段"); }
            }
            if (fields.Values.Any(f => f.Required)) { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "小游戏凭据不完整"); }
        }
    }
}
