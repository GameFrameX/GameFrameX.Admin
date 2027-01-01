using GameFrameX.Payment.Xsolla.Transaction;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Email.TencentSes;
using GameFrameX.Core.Logging;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using GameFrameX.Core.Serialization;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.Utility;

public class HostJsonContractTests
{
    [Fact]
    public void Configure_PreservesAdminJsonContract()
    {
        var options = new JsonSerializerOptions();

        HostJsonContract.Configure(options);

        var json = JsonSerializer.Serialize(new JsonContract
        {
            DisplayName = "Admin",
            CreatedTime = new DateTime(2026, 7, 10, 8, 9, 10, DateTimeKind.Local)
        }, options);

        Assert.Contains("\"DisplayName\":\"Admin\"", json);
        Assert.Contains("\"CreatedTime\":\"2026-07-10 08:09:10\"", json);
    }

    [Fact]
    public void Configure_IgnoresReferenceCycles()
    {
        var options = new JsonSerializerOptions();
        HostJsonContract.Configure(options);
        var value = new CyclicJsonContract { Name = "root" };
        value.Self = value;

        var json = JsonSerializer.Serialize(value, options);

        Assert.Contains("\"Name\":\"root\"", json);
    }

    [Fact]
    public void Configure_WritesIdentifierLongsAsStringsAndReadsThemBack()
    {
        var options = new JsonSerializerOptions();
        HostJsonContract.Configure(options);

        var json = JsonSerializer.Serialize(new IdentifierJsonContract
        {
            Id = 4664278385747429000,
            CreatedTime = 1784073600
        }, options);

        Assert.Contains("\"Id\":\"4664278385747429000\"", json);
        Assert.Contains("\"CreatedTime\":1784073600", json);

        var value = JsonSerializer.Deserialize<IdentifierJsonContract>(
            "{\"Id\":\"4664278385747429000\",\"CreatedTime\":1784073600}",
            options);

        Assert.NotNull(value);
        Assert.Equal(4664278385747429000, value.Id);
        Assert.Equal(1784073600, value.CreatedTime);
    }

    [Fact]
    public void ProtocolOptions_KeepNamingAndCaseSensitivity()
    {
        const string upper = "{\"DISPLAY_NAME\":\"test\"}";
        var strict = SendEmailTemplateData.ProtocolOptions;
        var tolerant = TransactionManager.ProtocolOptions;
        var camel = AppleJwsVerifier.ProtocolOptions;
        var sample = new { DisplayName = "test", EmptyValue = (string?)null, Day = DayOfWeek.Monday };
        Assert.Equal("{\"display_name\":\"test\",\"empty_value\":null,\"day\":1}", JsonHelper.Serialize(sample, strict));
        Assert.Equal(JsonHelper.Serialize(sample, strict), JsonHelper.Serialize(sample, tolerant));
        Assert.Equal("{\"displayName\":\"test\",\"emptyValue\":null,\"day\":1}", JsonHelper.Serialize(sample, camel));
        Assert.Equal(string.Empty, JsonHelper.Deserialize<JsonContract>(upper, strict)!.DisplayName);
        Assert.Equal("test", JsonHelper.Deserialize<JsonContract>(upper, tolerant)!.DisplayName);
        Assert.Equal(string.Empty, JsonHelper.Deserialize<JsonContract>("{\"DisplayName\":\"test\"}", camel)!.DisplayName);
    }

    [Fact]
    public void MonitorLogging_DoesNotShareResolversOrChangeFileLogging()
    {
        var first = new DefaultJsonTypeInfoResolver();
        var second = new DefaultJsonTypeInfoResolver();
        var options = LoggingJsonOptions.CreateMonitorLogging(first);
        Assert.True(options.IsReadOnly);
        Assert.Same(first, options.TypeInfoResolver);
        Assert.Same(second, LoggingJsonOptions.CreateMonitorLogging(second).TypeInfoResolver);
        Assert.Null(LoggingJsonOptions.Compact.ReferenceHandler);
        var sample = new CyclicJsonContract { Name = "中文" };
        sample.Self = sample;
        Assert.Equal("{\"Name\":\"中文\",\"Self\":null}", JsonHelper.Serialize(sample, options));
    }

    private sealed class JsonContract
    {
        public string DisplayName { get; init; } = string.Empty;

        public DateTime CreatedTime { get; init; }
    }

    private sealed class CyclicJsonContract
    {
        public string Name { get; init; } = string.Empty;

        public CyclicJsonContract? Self { get; set; }
    }

    private sealed class IdentifierJsonContract
    {
        public long Id { get; init; }

        public long CreatedTime { get; init; }
    }
}