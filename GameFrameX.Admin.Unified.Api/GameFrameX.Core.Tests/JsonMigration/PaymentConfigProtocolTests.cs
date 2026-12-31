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

    internal static PaymentConfigContract? Read(string json, JsonSerializerOptions options)
    {
        return JsonHelper.Deserialize<PaymentConfigContract>(json, options);
    }

    [Theory]
    [MemberData(nameof(JsonSerializerOptionsConsolidationTests.Pairs), MemberType = typeof(JsonSerializerOptionsConsolidationTests))]
    public void HistoricalPaymentConfig_PreservesRawBytesAndTypedRead(string key)
    {
        var pair = JsonSerializerOptionsConsolidationTests.Find(key);
        var original = Encoding.UTF8.GetBytes(HistoricalJson);
        Assert.Equal(HistoricalBytes(2), original);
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

    // 独立重建：git show bdb7fd0e:GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/JsonMigration/<文件>
    // JsonHelperMigrationParityTests.cs:217,249 用 System.Text.Json 默认选项分别按 IDictionary<string,string>
    // 与 string[] 写 UTF-8，数组另对照 JsonSerializerOptionsConsolidationTests.cs:678。
    // 第三行直接取后者 :829 的 C# 字符串值（未经重序列化），属性类型见 :604。
    internal static byte[] HistoricalBytes(int index)
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "JsonMigration", "HistoricalPaymentBytes.txt"), new UTF8Encoding(false, true));
        Assert.Equal(3, lines.Length);
        return Encoding.UTF8.GetBytes(lines[index]);
    }

    [Fact]
    public void HistoricalConfig_BindsTheOriginalStringProperty()
    {
        var config = Assert.IsType<PaymentConfigContract>(Read(HistoricalJson, JsonSerializerOptions.Default));
        using (var document = JsonDocument.Parse(HistoricalBytes(2)))
        {
            var first = document.RootElement.EnumerateObject().First();
            var property = typeof(PaymentConfigContract).GetProperty(first.Name)!;
            Assert.Equal(typeof(string), property.PropertyType);
            Assert.Equal("wx-中文", property.GetValue(config));
            Assert.Equal("m-1", config.MchId);
            Assert.Equal("k<>&'", config.ApiKey);
            Assert.True(config.IsSandbox);
        }
    }
}