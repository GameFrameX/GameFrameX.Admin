using System.Text;
using System.Text.Json;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.JsonMigration;

public sealed class PaymentConfigProtocolTests
{
    /// <summary>渠道支付 ConfigJson 的本地镜像（PascalCase 属性）。</summary>
    internal sealed class PaymentConfigContract
    {
        public string? AppId { get; set; }

        public string? MchId { get; set; }

        public string? ApiKey { get; set; }

        public bool IsSandbox { get; set; }

        public long MerchantId { get; set; }
    }

    internal const string HistoricalJson = "{\"AppId\":\"wx-中文\",\"MchId\":\"m-1\",\"ApiKey\":\"k<>&'\",\"IsSandbox\":true}";

    internal static PaymentConfigContract? Read(string json, JsonSerializerOptions options) =>
        JsonHelper.Deserialize<PaymentConfigContract>(json, options);

    [Theory]
    [MemberData(nameof(JsonSerializerOptionsConsolidationTests.Pairs), MemberType = typeof(JsonSerializerOptionsConsolidationTests))]
    public void HistoricalPaymentConfig_PreservesRawBytesAndTypedRead(string key)
    {
        var pair = JsonSerializerOptionsConsolidationTests.Find(key);
        var original = Encoding.UTF8.GetBytes(HistoricalJson);
        foreach (var options in new[] { pair.Legacy(), pair.Current() })
        {
            var raw = JsonSerializer.Deserialize<JsonElement>(HistoricalJson, options).GetRawText();
            Assert.Equal(original, Encoding.UTF8.GetBytes(raw));
        }

        var expected = Read(HistoricalJson, pair.Legacy());
        var actual = Read(HistoricalJson, pair.Current());
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(expected), JsonSerializer.SerializeToUtf8Bytes(actual));
    }
}
