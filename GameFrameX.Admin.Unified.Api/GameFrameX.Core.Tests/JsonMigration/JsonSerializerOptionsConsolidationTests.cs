using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameFrameX.Application.OwnershipMigration;
using GameFrameX.Client.Api.GrafanaLoki;
using GameFrameX.Client.Api.Integrations.Payment.Dto;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Google;
using GameFrameX.Core.Extension.Json;
using GameFrameX.Core.Logging;
using GameFrameX.Core.Service.PlatformCaptcha;
using GameFrameX.Core.Service.PlatformJwt;
using GameFrameX.Core.Service.PlatformLogging;
using GameFrameX.Core.Service.PlatformPasswordPolicy;
using GameFrameX.Core.Service.PlatformRateLimit;
using GameFrameX.Core.Utility;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Json;
using GameFrameX.Hub.Api.Dto.WebHook;
using GameFrameX.ObjectStorage.Abstract;
using GameFrameX.Payment.Xsolla.Option;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GameFrameX.Core.Tests.JsonMigration;

/// <summary>
/// C423 等价性测试：把 18 个被合并、迁移或替换的 <c>JsonSerializerOptions</c> 创建点按改动前（提交 5e11bbac）的初始化器逐字重建为旧实例，
/// 与其新归宿（<see cref="JsonSerializerOptionsProvider"/> 的共享只读实例，或 System.Text.Json 的只读单例）做属性快照与行为对照；
/// 历史 JSON 与生产入口再复核一遍；并守护生产代码不再在方法体内新建选项。
/// <para>
/// 等价判据：对同一输入的序列化字节、反序列化结果与异常类型相同。属性快照枚举 System.Text.Json 10.0 的全部 30 个公开可读实例属性
/// （清单以 10.0.15 的 System.Text.Json.dll 反编译为准，写死在 <see cref="ExpectedPropertyNames"/>，并用反射结果自检）；
/// 只有 IsReadOnly（共享实例只读）与首次使用前的 TypeInfoResolver（旧实例为 null，首次使用后框架自动补
/// DefaultJsonTypeInfoResolver.DefaultInstance）按判据归一，其余任何一项不同都判为不等价。
/// </para>
/// </summary>
public sealed class JsonSerializerOptionsConsolidationTests
{
    /// <summary>System.Text.Json 10.0.15 的 <c>JsonSerializerOptions</c> 公开可读实例属性（按名称序）。</summary>
    private static readonly string[] ExpectedPropertyNames =
    {
        "AllowDuplicateProperties", "AllowOutOfOrderMetadataProperties", "AllowTrailingCommas", "Converters", "DefaultBufferSize", "DefaultIgnoreCondition",
        "DictionaryKeyPolicy", "Encoder", "IgnoreNullValues", "IgnoreReadOnlyFields", "IgnoreReadOnlyProperties", "IncludeFields", "IndentCharacter", "IndentSize",
        "IsReadOnly", "MaxDepth", "NewLine", "NumberHandling", "PreferredObjectCreationHandling", "PropertyNameCaseInsensitive", "PropertyNamingPolicy",
        "ReadCommentHandling", "ReferenceHandler", "RespectNullableAnnotations", "RespectRequiredConstructorParameters", "TypeInfoResolver", "TypeInfoResolverChain",
        "UnknownTypeHandling", "UnmappedMemberHandling", "WriteIndented",
    };

    /// <summary>被合并、迁移或替换的 18 个创建点（change.md 去向表编号；#11 按原 indented 参数拆成两行，共 19 行对照）。</summary>
    private static readonly string[] ExpectedPairKeys =
    {
        "02", "03", "04", "05", "07", "08", "09", "10", "11a", "11b", "13", "14", "15", "16", "17", "18", "19", "20", "21",
    };

    private static readonly OptionPair[] Registry =
    {
        // #2 Application/Platform/EmbeddedJsonOptions.cs:29-31（Create 方法体内）
        new("02", "Application/Platform/EmbeddedJsonOptions.cs:29-31", "JsonSerializerOptionsProvider.Embedded",
            LegacyEmbedded,
            static () => JsonSerializerOptionsProvider.Embedded),
        // #3 Application/CommerceCenter/GameOrderFulfillment/GameOrderChannelRefundService.cs:21-24
        // private static readonly JsonSerializerOptions ConfigSerializerOptions = new() { PropertyNameCaseInsensitive = true, };
        new("03", "GameOrderChannelRefundService.cs:21-24", "JsonSerializerOptionsProvider.PlainCaseInsensitive",
            static () => new JsonSerializerOptions { PropertyNameCaseInsensitive = true, },
            static () => JsonSerializerOptionsProvider.PlainCaseInsensitive),
        // #4 Application/OwnershipMigration/Data/OwnershipFileScopeMap.cs:17-22
        // private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false, };
        new("04", "OwnershipFileScopeMap.cs:17-22", "JsonSerializerOptionsProvider.PlainCaseInsensitive",
            static () => new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            },
            static () => JsonSerializerOptionsProvider.PlainCaseInsensitive),
        // #5 Application/OwnershipMigration/OwnershipMigrationCommand.cs:36（方法内）
        // JsonHelper.Serialize(report, new JsonSerializerOptions { WriteIndented = true })
        new("05", "OwnershipMigrationCommand.cs:36", "JsonSerializerOptionsProvider.PlainIndented",
            static () => new JsonSerializerOptions { WriteIndented = true, },
            static () => JsonSerializerOptionsProvider.PlainIndented),
        // #7 Client.Api/GrafanaLoki/GrafanaLokiAnalyticsData.cs:16-19
        // private static readonly JsonSerializerOptions WireOptions = new(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, };
        new("07", "GrafanaLokiAnalyticsData.cs:16-19", "JsonSerializerOptionsProvider.FoundationSnakeCaseLower",
            static () => new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, },
            static () => JsonSerializerOptionsProvider.FoundationSnakeCaseLower),
        // #8 Client.Api/Integrations/Payment/Dto/Google/GoogleWebHookRequest.cs:16-19
        // private static readonly JsonSerializerOptions WireOptions = new(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, };
        new("08", "GoogleWebHookRequest.cs:16-19", "JsonSerializerOptionsProvider.FoundationCamelCase",
            static () => new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, },
            static () => JsonSerializerOptionsProvider.FoundationCamelCase),
        // #9 Client.Api/Integrations/Payment/Dto/XsollaWebHookRequest.cs:16-19
        // private static readonly JsonSerializerOptions WireOptions = new(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, };
        new("09", "XsollaWebHookRequest.cs:16-19", "JsonSerializerOptionsProvider.FoundationSnakeCaseLower",
            static () => new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, },
            static () => JsonSerializerOptionsProvider.FoundationSnakeCaseLower),
        // #10 Client.Api/Integrations/Payment/PaymentOptionSettingProvider.cs:34-37
        // private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true, };
        new("10", "PaymentOptionSettingProvider.cs:34-37", "JsonSerializerOptionsProvider.PlainCaseInsensitive",
            static () => new JsonSerializerOptions { PropertyNameCaseInsensitive = true, },
            static () => JsonSerializerOptionsProvider.PlainCaseInsensitive),
        // #11 Core/Logging/FileLoggingSink.cs:133-137（方法内，indented = false）
        // new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = indented, }
        new("11a", "FileLoggingSink.cs:133-137（indented = false）", "JsonSerializerOptionsProvider.PlainRelaxedEscaping",
            static () => new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false, },
            static () => JsonSerializerOptionsProvider.PlainRelaxedEscaping),
        // #11 Core/Logging/FileLoggingSink.cs:133-137（方法内，indented = true）
        new("11b", "FileLoggingSink.cs:133-137（indented = true）", "JsonSerializerOptionsProvider.PlainIndentedRelaxedEscaping",
            static () => new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true, },
            static () => JsonSerializerOptionsProvider.PlainIndentedRelaxedEscaping),
        // #13 Core/Service/File/FileService.cs:31
        // private static readonly JsonSerializerOptions ContentTypeJsonOptions = new();
        new("13", "FileService.cs:31", "System.Text.Json.JsonSerializerOptions.Default",
            static () => new JsonSerializerOptions(),
            static () => JsonSerializerOptions.Default),
        // #14 Core/Service/PlatformCaptcha/PlatformCaptchaConfigProvider.cs:13
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("14", "PlatformCaptchaConfigProvider.cs:13", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #15 Core/Service/PlatformJwt/PlatformJwtConfigService.cs:18
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("15", "PlatformJwtConfigService.cs:18", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #16 Core/Service/PlatformJwt/PlatformJwtRuntimeProvider.cs:14
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("16", "PlatformJwtRuntimeProvider.cs:14", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #17 Core/Service/PlatformLogging/PlatformLoggingConfigProvider.cs:15
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("17", "PlatformLoggingConfigProvider.cs:15", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #18 Core/Service/PlatformPasswordPolicy/PlatformPasswordPolicyConfigProvider.cs:16
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("18", "PlatformPasswordPolicyConfigProvider.cs:16", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #19 Core/Service/PlatformRateLimit/PlatformRateLimitConfigProvider.cs:12
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        new("19", "PlatformRateLimitConfigProvider.cs:12", "System.Text.Json.JsonSerializerOptions.Web",
            static () => new JsonSerializerOptions(JsonSerializerDefaults.Web),
            static () => JsonSerializerOptions.Web),
        // #20 Hub.Api/Dto/WebHook/TapdWebHookData.cs:11-14
        // private static readonly JsonSerializerOptions WireOptions = new(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, };
        new("20", "TapdWebHookData.cs:11-14", "JsonSerializerOptionsProvider.FoundationSnakeCaseLower",
            static () => new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, },
            static () => JsonSerializerOptionsProvider.FoundationSnakeCaseLower),
        // #21 ObjectStorage/GameFrameX.ObjectStorage.Abstract/ObjectStorageConfigNormalizer.cs:16-19
        // private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = false, };
        new("21", "ObjectStorageConfigNormalizer.cs:16-19", "System.Text.Json.JsonSerializerOptions.Default",
            static () => new JsonSerializerOptions { WriteIndented = false, },
            static () => JsonSerializerOptions.Default),
    };

    /// <summary>测试自用的结果渲染选项：按声明名严格输出，允许 NaN 等具名浮点字面量回写，与被测选项无关。</summary>
    private static readonly JsonSerializerOptions RenderOptions = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals, };

    /// <summary>框架内部的反射默认解析器单例（DefaultJsonTypeInfoResolver.DefaultInstance 为 internal）。</summary>
    private static readonly IJsonTypeInfoResolver ReflectionDefaultResolver = ReadReflectionDefaultResolver();

    private static readonly string[] JsonSerializerOptionsInitializerMembers =
    {
        "PropertyNamingPolicy", "PropertyNameCaseInsensitive", "DictionaryKeyPolicy", "Encoder", "WriteIndented", "DefaultIgnoreCondition", "NumberHandling",
        "ReadCommentHandling", "AllowTrailingCommas", "ReferenceHandler", "TypeInfoResolver", "UnknownTypeHandling", "UnmappedMemberHandling", "MaxDepth",
        "AllowDuplicateProperties", "IndentCharacter", "IndentSize", "NewLine", "IgnoreReadOnlyProperties", "IgnoreReadOnlyFields", "IncludeFields",
        "AllowOutOfOrderMetadataProperties", "PreferredObjectCreationHandling", "RespectNullableAnnotations", "RespectRequiredConstructorParameters", "Converters",
    };

    public static IEnumerable<object[]> Pairs()
    {
        return Registry.Select(pair => new object[] { pair.Key, });
    }

    [Fact]
    public void PropertyList_MatchesReflection()
    {
        var reflected = typeof(JsonSerializerOptions)
                        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .Where(property => property.CanRead)
                        .Select(property => property.Name)
                        .OrderBy(name => name, StringComparer.Ordinal)
                        .ToArray();

        Assert.Equal(ExpectedPropertyNames.OrderBy(name => name, StringComparer.Ordinal).ToArray(), reflected);
    }

    [Fact]
    public void Registry_CoversExactlyTheEighteenMigratedCreationSites()
    {
        Assert.Equal(ExpectedPairKeys, Registry.Select(pair => pair.Key).ToArray());
    }

    [Fact]
    public void Registry_EverySharedInstanceIsCoveredByAPair()
    {
        var providerInstances = new JsonSerializerOptions[]
        {
            JsonSerializerOptionsProvider.PlainCaseInsensitive, JsonSerializerOptionsProvider.FoundationSnakeCaseLower, JsonSerializerOptionsProvider.FoundationCamelCase,
            JsonSerializerOptionsProvider.Embedded, JsonSerializerOptionsProvider.PlainIndented, JsonSerializerOptionsProvider.PlainRelaxedEscaping,
            JsonSerializerOptionsProvider.PlainIndentedRelaxedEscaping,
        };
        var targets = Registry.Select(pair => pair.Current()).ToList();
        foreach (var instance in providerInstances)
        {
            Assert.Contains(targets, target => ReferenceEquals(target, instance));
        }

        Assert.Contains(targets, target => ReferenceEquals(target, JsonSerializerOptions.Default));
        Assert.Contains(targets, target => ReferenceEquals(target, JsonSerializerOptions.Web));
    }

    [Fact]
    public void Provider_SevenSharedInstances_AreDistinctReadOnlySingletons()
    {
        var instances = new Dictionary<string, JsonSerializerOptions>
        {
            ["PlainCaseInsensitive"] = JsonSerializerOptionsProvider.PlainCaseInsensitive,
            ["FoundationSnakeCaseLower"] = JsonSerializerOptionsProvider.FoundationSnakeCaseLower,
            ["FoundationCamelCase"] = JsonSerializerOptionsProvider.FoundationCamelCase,
            ["Embedded"] = JsonSerializerOptionsProvider.Embedded,
            ["PlainIndented"] = JsonSerializerOptionsProvider.PlainIndented,
            ["PlainRelaxedEscaping"] = JsonSerializerOptionsProvider.PlainRelaxedEscaping,
            ["PlainIndentedRelaxedEscaping"] = JsonSerializerOptionsProvider.PlainIndentedRelaxedEscaping,
        };

        Assert.True(instances.Values.Distinct().Count() == 7, "七个共享实例必须两两不同");
        foreach (var entry in instances)
        {
            var instance = entry.Value;
            Assert.True(instance.IsReadOnly, entry.Key + " 必须是只读实例");
            Assert.Same(instance, typeof(JsonSerializerOptionsProvider).GetField(entry.Key, BindingFlags.Public | BindingFlags.Static)!.GetValue(null));
            Assert.Throws<InvalidOperationException>(() => instance.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
            Assert.Throws<InvalidOperationException>(() => instance.Converters.Add(new JsonStringEnumConverter()));
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void LegacyInstance_BeforeFirstUse_HasMutableWindowThatClosesOnFirstUse(string key)
    {
        var pair = Find(key);
        var legacy = pair.Legacy();
        var current = pair.Current();
        var resolverBefore = legacy.TypeInfoResolver;

        WarmUp(legacy);

        Assert.True(legacy.IsReadOnly, pair.Key + " 旧实例首次使用后应被框架锁定为只读");
        Assert.Equal(DescribeResolver(current.TypeInfoResolver), DescribeResolver(legacy.TypeInfoResolver));
        if (ReferenceEquals(current.TypeInfoResolver, ReflectionDefaultResolver))
        {
            // 判据的依据：旧实例首次使用前解析器为 null 或默认解析器，首次使用后与共享实例持有同一个 DefaultJsonTypeInfoResolver.DefaultInstance
            Assert.True(resolverBefore is null || ReferenceEquals(resolverBefore, ReflectionDefaultResolver), pair.Key + " 旧实例首次使用前的解析器既不是 null 也不是默认解析器");
            Assert.Same(ReflectionDefaultResolver, legacy.TypeInfoResolver);
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void PropertySnapshot_HarnessSelfCheck_LegacyVersusFreshLegacyCopy(string key)
    {
        var pair = Find(key);
        var first = pair.Legacy();
        var second = pair.Legacy();

        WarmUp(first);
        WarmUp(second);

        AssertSameSnapshot(first, second, pair.Key + " 旧实例两两对照");
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void PropertySnapshot_LegacyInitializerEqualsSharedInstance(string key)
    {
        var pair = Find(key);
        var legacy = pair.Legacy();
        var current = pair.Current();

        WarmUp(legacy);

        AssertSameSnapshot(legacy, current, pair.Key + " " + pair.Origin + " → " + pair.Destination);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void SerializeBehavior_SameBytes_LegacyVersusShared(string key)
    {
        var pair = Find(key);
        foreach (var payload in Payloads())
        {
            CompareOutcomes(pair, payload.Name + " / JsonSerializer.Serialize", options => JsonSerializer.Serialize(payload.Value, options));
            CompareOutcomes(pair, payload.Name + " / JsonSerializer.SerializeToUtf8Bytes", options => Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(payload.Value, options)));
            if (payload.Value is string[] strings)
            {
                Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(strings, pair.Legacy()),
                    JsonHelper.SerializeToUtf8Bytes(payload.Value, pair.Current()));
            }

            if (payload.Value is not null)
            {
                CompareOutcomes(pair, payload.Name + " / 按运行时类型的 Type 重载", options => JsonSerializer.Serialize(payload.Value, payload.Value.GetType(), options));
            }

            CompareOutcomes(pair, payload.Name + " / JsonHelper.Serialize", options => JsonHelper.Serialize(payload.Value!, options));
            CompareOutcomes(pair, payload.Name + " / JsonHelper.SerializeToUtf8Bytes", options => Convert.ToHexString(JsonHelper.SerializeToUtf8Bytes(payload.Value!, options)));
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void DeserializeBehavior_SameResultsAndExceptionTypes_LegacyVersusShared(string key)
    {
        var pair = Find(key);
        var legacy = pair.Legacy();
        var current = pair.Current();
        foreach (var json in Inputs())
        {
            foreach (var reader in Readers)
            {
                var expected = Outcome(() => reader.Read(json, legacy));
                var actual = Outcome(() => reader.Read(json, current));
                Assert.True(string.Equals(expected, actual, StringComparison.Ordinal),
                    pair.Key + " " + pair.Origin + " → " + pair.Destination + " / 输入 " + Show(json) + " / " + reader.Name + "\n旧实例: " + expected + "\n新实例: " + actual);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void HistoricalJson_SameReadResultAndWriteBytes_LegacyVersusShared(string key)
    {
        var pair = Find(key);
        var legacy = pair.Legacy();
        var current = pair.Current();
        foreach (var sample in History())
        {
            CompareOutcomes(pair, sample.Name + " / JsonElement 直读", options => JsonSerializer.Deserialize<JsonElement>(sample.Json, options).GetRawText());
            if (sample.TypedRead is not null)
            {
                CompareOutcomes(pair, sample.Name + " / 强类型读", options => sample.TypedRead(sample.Json, options));
            }

            if (sample.Write is null)
            {
                continue;
            }

            CompareOutcomes(pair, sample.Name + " / 写", sample.Write);
            // 固定值（C422 抄录）只对产生它的那个实例成立：Web 默认、Embedded
            if (sample.PinnedWrite is not null && ReferenceEquals(pair.Current(), sample.PinnedFor))
            {
                Assert.True(string.Equals(sample.PinnedWrite, sample.Write(legacy), StringComparison.Ordinal), pair.Key + " " + sample.Name + " 旧实例写出的字节与固定值不同");
                Assert.True(string.Equals(sample.PinnedWrite, sample.Write(current), StringComparison.Ordinal), pair.Key + " " + sample.Name + " 新实例写出的字节与固定值不同");
            }
        }
    }

    /// <summary>文件日志行：生产入口（方法内原先每次调用新建）与旧的内联选项逐字节相同，缩进与转义随参数不变。</summary>
    [Fact]
    public void FileLoggingSink_ProductionOutput_EqualsLegacyInlineOptions()
    {
        var serialize = typeof(LogMessage).Assembly.GetType("GameFrameX.Core.Logging.FileLoggingSink")!.GetMethod("SerializeMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var message in LoggingMessages())
        {
            foreach (var indented in new[] { false, true, })
            {
                var legacy = JsonSerializer.Serialize(message, new JsonSerializerOptions
                {
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                    WriteIndented = indented,
                });
                var production = Outcome(() => (string)serialize.Invoke(null, new object[] { message, indented, })!);
                Assert.True(string.Equals("返回 " + legacy, production, StringComparison.Ordinal), "FileLoggingSink indented=" + indented + "\n旧内联选项: " + legacy + "\n生产入口: " + production);
            }
        }
    }

    /// <summary>平台配置：四个可离线驱动的 Provider 的公开读写入口（现用 JsonSerializerOptions.Web）与旧的 new(JsonSerializerDefaults.Web) 相同，并与 C422 固定值一致。</summary>
    [Fact]
    public void PlatformConfigProviders_ProductionReadWrite_EqualLegacyWebDefaults()
    {
        // 旧实例：PlatformCaptchaConfigProvider.cs:13、PlatformLoggingConfigProvider.cs:15、PlatformPasswordPolicyConfigProvider.cs:16、PlatformRateLimitConfigProvider.cs:12
        // private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
        var legacy = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        const string captchaJson = "{\"isEnabled\":true,\"version\":3,\"captchaType\":10,\"codeLength\":6,\"expirySeconds\":120,\"ignoreCase\":false,\"imageOption\":{\"animation\":true,\"fontSize\":36,\"width\":150,\"height\":50,\"bubbleMinRadius\":5,\"bubbleMaxRadius\":10,\"bubbleCount\":3,\"bubbleThickness\":1,\"interferenceLineCount\":3,\"fontFamily\":\"kaiti\",\"frameDelay\":300,\"backgroundColor\":\"#ffffff\",\"foregroundColors\":\"\",\"quality\":100,\"textBold\":true}}";
        const string loggingJson = "{\"file\":{\"isEnabled\":true,\"fileName\":\"data/logs/{0:yyyyMMdd}_{1}.log\",\"append\":true,\"fileSizeLimitBytes\":10485760,\"maxRollingFiles\":30},\"database\":{\"isEnabled\":true,\"minimumLevel\":\"Information\"},\"elasticSearch\":{\"isEnabled\":false,\"serverUris\":[],\"defaultIndex\":\"adminnet\"},\"monitor\":{\"globalEnabled\":true,\"bahLogLevel\":\"Information\",\"withReturnValue\":true,\"returnValueThreshold\":500,\"jsonBehavior\":\"OnlyJson\",\"jsonIndented\":false,\"useUtcTimestamp\":false}}";
        const string passwordPolicyJson = "{\"strongPassword\":false,\"passwordStrengthValidation\":\"^(?=.*\\\\d)(?=.*[a-z])(?=.*[A-Z])(?=.*[~@#$%*\\\\-\\u002B=:,?\\\\\\\\\\\\[\\\\]\\\\{\\\\}]).{6,16}$\",\"passwordStrengthValidationMsg\":\"\\u5BC6\\u7801\\u5FC5\\u987B\\u5305\\u542B\\u5927\\u5C0F\\u5199\\u5B57\\u6BCD\\u3001\\u6570\\u5B57\\u548C\\u7279\\u6B8A\\u5B57\\u7B26\\u7684\\u7EC4\\u5408\\uFF0C\\u957F\\u5EA6\\u57286-16\\u4E4B\\u95F4\"}";
        const string rateLimitJson = "{\"isEnabled\":true,\"version\":1,\"permitLimit\":20,\"windowSeconds\":1,\"queueLimit\":0}";

        var captcha = new PlatformCaptchaSettings
        {
            Version = 3, CaptchaType = 10, CodeLength = 6, ExpirySeconds = 120, IgnoreCase = false, IsEnabled = true,
        };
        Assert.Equal(captchaJson, JsonHelper.Serialize(captcha, legacy));
        Assert.Equal(captchaJson, PlatformCaptchaConfigProvider.Serialize(captcha));
        Assert.Equal(Render(JsonSerializer.Deserialize<PlatformCaptchaSettings>(captchaJson, legacy)), Render(PlatformCaptchaConfigProvider.Deserialize(captchaJson)));
        Assert.Equal(loggingJson, JsonHelper.Serialize(PlatformLoggingConfigProvider.CreateDefaultSettings(), legacy));
        Assert.Equal(loggingJson, PlatformLoggingConfigProvider.Serialize(PlatformLoggingConfigProvider.CreateDefaultSettings()));
        Assert.Equal(Render(JsonSerializer.Deserialize<PlatformLoggingSettings>(loggingJson, legacy)), Render(PlatformLoggingConfigProvider.Deserialize(loggingJson)));
        Assert.Equal(passwordPolicyJson, JsonHelper.Serialize(PlatformPasswordPolicyConfigProvider.CreateDefaultSettings(), legacy));
        Assert.Equal(passwordPolicyJson, PlatformPasswordPolicyConfigProvider.Serialize(PlatformPasswordPolicyConfigProvider.CreateDefaultSettings()));
        Assert.Equal(Render(JsonSerializer.Deserialize<PlatformPasswordPolicySettings>(passwordPolicyJson, legacy)), Render(PlatformPasswordPolicyConfigProvider.Deserialize(passwordPolicyJson)));
        Assert.Equal(rateLimitJson, JsonHelper.Serialize(PlatformRateLimitConfigProvider.CreateDefaultSettings(), legacy));
        Assert.Equal(rateLimitJson, PlatformRateLimitConfigProvider.Serialize(PlatformRateLimitConfigProvider.CreateDefaultSettings()));
        Assert.Equal(Render(JsonSerializer.Deserialize<PlatformRateLimitSettings>(rateLimitJson, legacy)), Render(PlatformRateLimitConfigProvider.Deserialize(rateLimitJson)));

        // 两个 JWT Provider 的读写方法需要数据库，这里按它们的同一表达式（JsonHelper.Serialize / JsonHelper.Deserialize）比较旧实例与共享实例
        var jwt = PlatformJwtRuntimeProvider.BuildDefaultSettings();
        var legacyJwt = JsonHelper.Serialize(jwt, legacy);
        Assert.Equal(legacyJwt, JsonHelper.Serialize(jwt, JsonSerializerOptions.Web));
        Assert.Equal(Render(JsonHelper.Deserialize<PlatformJwtSettings>(legacyJwt, legacy)), Render(JsonHelper.Deserialize<PlatformJwtSettings>(legacyJwt, JsonSerializerOptions.Web)));
    }

    /// <summary>第三方线缆解析入口（Loki、Google、Xsolla、TAPD，现用提供类实例）与旧的本地实例读入、写出结果相同。</summary>
    [Fact]
    public void WebHookParsers_ProductionParseAndSerialize_EqualLegacyLocalInstances()
    {
        // 旧实例：GrafanaLokiAnalyticsData.cs:16、XsollaWebHookRequest.cs:16、TapdWebHookData.cs:11
        var legacySnake = new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, };
        // 旧实例：GoogleWebHookRequest.cs:16
        var legacyCamel = new JsonSerializerOptions(JsonHelper.DefaultOptions) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, };

        foreach (var json in WebhookInputs())
        {
            Assert.Equal(Outcome(() => Render(JsonSerializer.Deserialize<GoogleWebHookRequest>(json!, legacyCamel))), Outcome(() => Render(GoogleWebHookRequest.Parse(json!))));
            Assert.Equal(Outcome(() => Render(JsonSerializer.Deserialize<XsollaWebHookOrderPaidRequest>(json!, legacySnake), typeof(XsollaWebHookOrderPaidRequest))),
                Outcome(() => Render(XsollaWebHookRequest.Parse<XsollaWebHookOrderPaidRequest>(json!), typeof(XsollaWebHookOrderPaidRequest))));
            Assert.Equal(Outcome(() => Render(JsonSerializer.Deserialize<XsollaWebHookUserValidationRequest>(json!, legacySnake), typeof(XsollaWebHookUserValidationRequest))),
                Outcome(() => Render(XsollaWebHookRequest.Parse<XsollaWebHookUserValidationRequest>(json!), typeof(XsollaWebHookUserValidationRequest))));
            Assert.Equal(Outcome(() => Render(JsonSerializer.Deserialize<TapdWebHookData>(json!, legacySnake))), Outcome(() => Render(TapdWebHookData.Parse(json!))));
        }

        // 对照不是空转：四条合法请求体经生产入口读入后都能完整渲染（渲染失败时上面的对照会退化为只比较异常类型）
        var valid = WebhookInputs();
        Assert.StartsWith("返回 {", Outcome(() => Render(GoogleWebHookRequest.Parse(valid[8]!), typeof(GoogleWebHookRequest))));
        Assert.StartsWith("返回 {", Outcome(() => Render(XsollaWebHookRequest.Parse<XsollaWebHookOrderPaidRequest>(valid[10]!), typeof(XsollaWebHookOrderPaidRequest))));
        Assert.StartsWith("返回 {", Outcome(() => Render(XsollaWebHookRequest.Parse<XsollaWebHookUserValidationRequest>(valid[11]!), typeof(XsollaWebHookUserValidationRequest))));
        Assert.StartsWith("返回 {", Outcome(() => Render(TapdWebHookData.Parse(valid[12]!))));

        var google = new GoogleWebHookRequest
        {
            Message = new GoogleWebHookInputMessage { Data = "中文<d>'\"", messageId = "m-1", message_id = "m-1", publishTime = "2026-12-19T10:00:00Z", publish_time = "2026-12-19T10:00:00Z", },
            Subscription = "projects/p/topics/t",
        };
        Assert.Equal(JsonHelper.Serialize(google, legacyCamel), google.ToString());

        var loki = new GrafanaLokiAnalyticsData
        {
            Streams = { new GrafanaLokiAnalyticsDataStreamsItem { Stream = { ["app"] = "admin", ["env"] = "prod", }, Values = { new List<string> { "1700000000000000000", "{\"k\":1}" }, }, }, },
        };
        Assert.Equal(JsonHelper.Serialize(loki, legacySnake), loki.ToJson());
    }

    /// <summary>对象存储配置的字段级脱敏在无 Schema 时只剩 ToJsonString（现用 JsonSerializerOptions.Default），与旧的 WriteOptions 输出相同。</summary>
    [Fact]
    public void ObjectStorageConfigNormalizer_WithoutSchema_EqualsLegacyWriteOptions()
    {
        // 旧实例：ObjectStorageConfigNormalizer.cs:16
        // private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = false, };
        var legacy = new JsonSerializerOptions { WriteIndented = false, };
        foreach (var json in new[] { "{\"b\":1,\"a\":\"中文<\\\"值\\\">\",\"arr\":[1,2.5,null,true,\"中\"],\"big\":9007199254740993,\"esc\":\"\\u003Cb\\u003E\"}", "{}", "{\"中文键\":[{\"x\":null},true]}", })
        {
            var legacyJson = JsonNode.Parse(json)!.ToJsonString(legacy);
            var production = ObjectStorageConfigNormalizer.MaskFields(null!, "aliyun", json);
            Assert.True(string.Equals(legacyJson, production, StringComparison.Ordinal), "ObjectStorageConfigNormalizer 输入 " + Show(json) + "\n旧实例: " + legacyJson + "\n生产入口: " + production);
        }
    }

    /// <summary>
    /// 守护：生产代码里方法体内的 new JsonSerializerOptions 只允许两处——MonitorLoggingFilter 的按键缓存（解析器随运行时忽略项变化）
    /// 与 ProjectJsonSerializerOptions.CreateDefault（第 1 个创建点，设计保留）；其余共享实例一律在类型初始化时创建。
    /// </summary>
    [Fact]
    public void Production_NoInMethodNewJsonSerializerOptionsBeyondAllowList()
    {
        var allowList = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["GameFrameX.Core/Logging/MonitorLoggingFilter.cs"] = 1,
            ["GameFrameX.Core.Extension/Json/ProjectJsonSerializerOptions.cs"] = 1,
        };
        var offenders = new List<string>();
        var allowListedCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var root = SolutionRoot();
        foreach (var file in ProductionSources(root))
        {
            var relative = ToRelative(root, file);
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (!IsJsonSerializerOptionsCreation(node, out var kind) || !IsInsideMethodBody(node))
                {
                    continue;
                }

                var line = tree.GetLineSpan(node.Span).StartLinePosition.Line + 1;
                if (allowList.ContainsKey(relative))
                {
                    allowListedCounts[relative] = allowListedCounts.GetValueOrDefault(relative) + 1;
                    continue;
                }

                offenders.Add(relative + ":" + line + "（" + kind + "）");
            }
        }

        Assert.True(offenders.Count == 0,
            "生产代码不得在方法体内 new JsonSerializerOptions（共享实例请用 JsonSerializerOptionsProvider，或框架只读单例 JsonSerializerOptions.Default / Web），违例清单:" + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
        foreach (var entry in allowList)
        {
            Assert.True(allowListedCounts.GetValueOrDefault(entry.Key) == entry.Value,
                "白名单文件 " + entry.Key + " 的方法内创建点数应为 " + entry.Value + "，实际 " + allowListedCounts.GetValueOrDefault(entry.Key) + "（白名单只减不增）");
        }
    }

    #region 旧初始化器（逐字抄录自 5e11bbac）

    // #2 Application/Platform/EmbeddedJsonOptions.cs:29-31
    // var options = new JsonSerializerOptions(JsonHelper.DefaultOptions);
    // ProjectJsonSerializerOptions.ApplyLongIdentifierStringContract(options);
    // return options;
    private static JsonSerializerOptions LegacyEmbedded()
    {
        var options = new JsonSerializerOptions(JsonHelper.DefaultOptions);
        ProjectJsonSerializerOptions.ApplyLongIdentifierStringContract(options);
        return options;
    }

    #endregion

    #region 负载、输入与历史样本

    private sealed class SampleContract
    {
        public long Id { get; set; }

        public long? OwnerId { get; set; }

        public long Count { get; set; }

        public string? Name { get; set; }

        public DayOfWeek Day { get; set; }

        public DateTime At { get; set; }

        public DateTime? LocalAt { get; set; }

        public decimal Amount { get; set; }

        public double Ratio { get; set; }

        public List<long>? Ids { get; set; }

        public string[]? Tags { get; set; }

        public NestedContract? Inner { get; set; }

        public Dictionary<string, string>? Extra { get; set; }

        public string? Note { get; set; }
    }

    private sealed class NestedContract
    {
        public string? Note { get; set; }

        public decimal Amount { get; set; }

        public NestedContract? Deeper { get; set; }
    }

    /// <summary>游标负载的本地镜像（PurchaseOrderCursorCodec 的私有 CursorPayload 属性名）。</summary>
    private sealed class CursorPayloadContract
    {
        public int Version { get; set; }

        public long SnapshotId { get; set; }

        public int Offset { get; set; }
    }

    /// <summary>迁移归类条目的本地镜像（OwnershipFileScopeMap 的私有 EntryPayload 属性名）。</summary>
    private sealed class ScopeEntryContract
    {
        public long FileId { get; set; }

        public string FileScope { get; set; } = string.Empty;

        public string SourceModule { get; set; } = string.Empty;

        public long? OwnerUserId { get; set; }

        public long? ApplicationId { get; set; }
    }

    /// <summary>对象存储 ConfigJson 的本地镜像（PascalCase 属性）。</summary>
    private sealed class StorageConfigContract
    {
        public string? BucketName { get; set; }

        public string? AccessKeyId { get; set; }

        public string? PublicBaseUrl { get; set; }

        public string? Region { get; set; }
    }

    /// <summary>腾讯 SES 模板变量的本地镜像（snake_case 线缆属性名）。</summary>
    private sealed class TemplateDataContract
    {
        public string? Username { get; set; }

        public string? VerificationCode { get; set; }

        public string? ExpiryMinutes { get; set; }
    }

    private sealed class PayloadCase
    {
        public PayloadCase(string name, object? value)
        {
            Name = name;
            Value = value;
        }

        public string Name { get; }

        public object? Value { get; }
    }

    private static IEnumerable<PayloadCase> Payloads()
    {
        var full = new SampleContract
        {
            Id = 9007199254740993, OwnerId = 5, Count = 3, Name = "中文<>&'\"+", Day = DayOfWeek.Monday,
            At = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc), LocalAt = new DateTime(2026, 12, 19, 9, 2, 3, DateTimeKind.Local),
            Amount = 12.34m, Ratio = 0.5, Ids = new List<long> { 1, 9007199254740993, -5, }, Tags = new[] { "a", "中文", null!, "", },
            Inner = new NestedContract { Note = "<n>&'", Amount = 1.5m, Deeper = new NestedContract { Note = "deep" }, },
            Extra = new Dictionary<string, string> { ["KeyOne"] = "v<", ["键二"] = "值&", ["nil"] = null!, }, Note = null,
        };
        yield return new PayloadCase("PascalCase 对象（全字段，含 null 属性）", full);
        yield return new PayloadCase("匿名对象", new { Schema = 1, Title = "履约<通知>&'\"", Nullable = (string?)null, Big = 9007199254740993L, Flag = true, Tags = new[] { "a", "中文", }, });
        yield return new PayloadCase("null 根", null);
        yield return new PayloadCase("全 null / 默认值属性对象", new SampleContract());
        yield return new PayloadCase("枚举根", DayOfWeek.Monday);
        yield return new PayloadCase("本地时间根", new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Local));
        yield return new PayloadCase("UTC 时间根", new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc));
        yield return new PayloadCase("long 根", 9007199254740993L);
        yield return new PayloadCase("List<long> 根", new List<long> { 1, 9007199254740993, -5, });
        yield return new PayloadCase("含中文与 < > & ' + 的字符串根", "中文<>&'+\"\\");
        yield return new PayloadCase("字典根（PascalCase 键与中文键）", new Dictionary<string, object?>
        {
            ["KeyOne"] = 1, ["键二"] = "值<", ["nil"] = null, ["nested"] = new Dictionary<string, string> { ["InnerKey"] = "v", },
        });
        yield return new PayloadCase("三层嵌套对象", new SampleContract { Id = 7, Inner = new NestedContract { Note = "<n>", Amount = 12.34m, Deeper = new NestedContract { Note = "deep<>&'", }, }, });
        yield return new PayloadCase("NaN 与 Infinity 属性", new { Ratio = double.NaN, Positive = double.PositiveInfinity, Negative = double.NegativeInfinity, });
        yield return new PayloadCase("JsonElement", JsonSerializer.SerializeToElement(new { a = 1, b = "<中文>", c = new[] { 1.5, true, (object?)null, }, }));
        yield return new PayloadCase("JsonNode", JsonNode.Parse("{\"a\":1,\"b\":\"中文\",\"c\":[1,null,true]}"));
        yield return new PayloadCase("string[] 含 null 与空串", new[] { "appId", "wx-中文\"<b>&", null!, "", });
        yield return new PayloadCase("迁移报告 OwnershipMigrationReport", new OwnershipMigrationReport { Mode = "verify", ApplicationId = 1300000000001, CanSwitch = true, Committed = true, });
        yield return new PayloadCase("内嵌列 List<GamePropItem>", new List<GamePropItem> { new() { Id = 31950207482437, ItemId = 10001, Count = 1, Star = 0, }, });
        yield return new PayloadCase("Loki 负载", new GrafanaLokiAnalyticsData
        {
            Streams = { new GrafanaLokiAnalyticsDataStreamsItem { Stream = { ["app"] = "x", }, Values = { new List<string> { "1700000000000000000", "{\"k\":1}" }, }, }, },
        });
        yield return new PayloadCase("空匿名对象", new { });
    }

    private static string?[] Inputs()
    {
        return new string?[]
        {
            // null、空串、纯空白、null 字面量、非法 JSON
            null, string.Empty, "   ", "\t\r\n", "null", "{", "not-json", "[1,", "{\"Id\":\"abc\"}", "{\"Id\":true}", "{\"Count\":[1]}", "{\"At\":\"not-a-date\"}", "{\"Ids\":{}}",
            // 尾逗号与注释
            "{\"Id\":3,}", "[1,2,]", "/* 头 */ {\"Id\":3}", "// 行注释\n{\"Id\":3}", "{\"Id\":3 /* 尾 */}",
            // 数字写成字符串
            "{\"Id\":\"3\",\"OwnerId\":\"5\",\"Count\":\"7\",\"Ids\":[\"1\",\"2\"],\"Ratio\":\"0.5\",\"Amount\":\"12.34\"}",
            "{\"Id\":9007199254740993,\"OwnerId\":null,\"Count\":-1}",
            // 未知成员与重复属性
            "{\"Id\":3,\"Unknown\":1}", "{\"Id\":1,\"Id\":2}",
            // 枚举：数字、名称、非法名称
            "{\"Day\":1}", "{\"Day\":\"Monday\"}", "{\"Day\":\"Nope\"}", "{\"Day\":null}",
            // 日期
            "\"2026-12-19T01:02:03Z\"", "{\"At\":\"2026-12-19T01:02:03+08:00\"}", "{\"LocalAt\":\"2026-12-19T09:02:03\"}",
            // 具名浮点字面量与字符串
            "{\"Ratio\":NaN}", "{\"Ratio\":\"NaN\"}", "{\"Ratio\":Infinity}", "{\"Ratio\":-Infinity}",
            // 中文与 HTML 敏感字符
            "{\"Name\":\"中文<>&'+\"}", "{\"Name\":\"\\u4E2D\\u6587\"}",
            // 数组、字典与标量
            "[1,\"2\",9007199254740993]", "{\"a\":{\"x\":1},\"b\":[true,null,\"中文\"]}", "[]", "{}", "\"text\"", "\"\"", "123", "-1", "true", "1.5",
            // camelCase 键名
            "{\"id\":3,\"ownerId\":\"5\",\"count\":7,\"name\":\"n\",\"day\":\"Monday\",\"at\":\"2026-12-19T01:02:03Z\",\"ids\":[\"1\",\"2\"],\"inner\":{\"note\":\"x\"},\"extra\":{\"k\":\"v\"}}",
            // snake_case 键名
            "{\"id\":3,\"owner_id\":\"5\",\"count\":7,\"name\":\"n\",\"day\":\"Monday\",\"at\":\"2026-12-19T01:02:03Z\",\"ids\":[1,2],\"inner\":{\"note\":\"x\"}}",
            // PascalCase 键名
            "{\"Id\":3,\"OwnerId\":\"5\",\"Count\":7,\"Name\":\"n\",\"Day\":\"Monday\",\"At\":\"2026-12-19T01:02:03Z\",\"Ids\":[1,\"2\"],\"Inner\":{\"Note\":\"x\"},\"Extra\":{\"k\":\"v\"}}",
            // 全大写键名（读大小写敏感的实例不会绑定）
            "{\"ID\":3,\"OWNERID\":\"5\",\"COUNT\":7,\"NAME\":\"n\",\"INNER\":{\"NOTE\":\"x\"}}",
            // 全 null 属性
            "{\"Id\":null,\"OwnerId\":null,\"Count\":null,\"Name\":null,\"Ids\":null,\"Inner\":null,\"Day\":null,\"Ratio\":null}",
        };
    }

    private static string?[] WebhookInputs()
    {
        return new string?[]
        {
            null, string.Empty, "  ", "null", "{", "not-json", "[]", "{}",
            "{\"message\":{\"data\":\"eyJvcmRlcklkIjoiUE8tMSJ9\",\"messageId\":\"msg-1\",\"publishTime\":\"2026-12-19T10:00:00Z\"},\"subscription\":\"projects/p/topics/t\",\"version\":\"1.0\"}",
            "{\"Message\":{\"Data\":\"PGQ+\"},\"Subscription\":\"sub\"}",
            "{\"notification_type\":\"order_paid\",\"order\":{\"id\":1,\"external_id\":\"PO-1\",\"user\":{\"id\":\"u\",\"name\":\"玩家<名字>\"},\"purchase\":{\"items\":[{\"sku\":\"sku-中文\",\"name\":\"金币\",\"quantity\":2}]}},\"transaction\":{\"id\":1},\"custom_parameters\":{\"x\":1}}",
            "{\"notification_type\":\"user_validation\",\"user\":{\"id\":\"u\",\"name\":\"玩家<名字>\",\"country\":\"CN\"}}",
            "{\"workspace_id\":\"w-1\",\"event\":{\"workspace_id\":\"w-1\",\"object_info\":{\"current_owner\":\"o\",\"name\":\"需求<b>\",\"title\":\"标题\"},\"user\":\"u\",\"object_type\":\"story\",\"id\":\"101\",\"timestamp\":1700000000,\"event_key\":\"key\",\"from\":\"from\",\"event_id\":\"e-1\"}}",
            "{\"notification_type\":\"order_paid\",}", "/* c */ {\"notification_type\":\"x\"}",
        };
    }

    private static IEnumerable<LogMessage> LoggingMessages()
    {
        yield return new LogMessage
        {
            LogLevel = Microsoft.Extensions.Logging.LogLevel.Information, LogName = "GameFrameX.Core.Tests",
            LogDateTime = new DateTime(2026, 12, 20, 10, 11, 12, DateTimeKind.Utc), EventId = new Microsoft.Extensions.Logging.EventId(7, "event-name"),
            ThreadId = 3, TraceId = "trace-0001", Message = "中文<日志>&'\"",
        };
        var contextual = new LogMessage { LogLevel = Microsoft.Extensions.Logging.LogLevel.Warning, Message = null! };
        contextual.Context["orderId"] = 9007199254740993L;
        contextual.Context["名称"] = "<值>&\"";
        contextual.Context["nil"] = null;
        yield return contextual;
        yield return new LogMessage
        {
            LogLevel = Microsoft.Extensions.Logging.LogLevel.Error, Message = "带<异常>", Exception = new InvalidOperationException("中文<异常>&'"),
        };
    }

    private static IEnumerable<HistoryCase> History()
    {
        // 平台配置（system_config.Value 列，Web 默认实例读写）
        yield return new HistoryCase("平台配置 captcha", "{\"isEnabled\":true,\"version\":3,\"captchaType\":10,\"codeLength\":6,\"expirySeconds\":120,\"ignoreCase\":false,\"imageOption\":{\"animation\":true,\"fontSize\":36,\"width\":150,\"height\":50,\"bubbleMinRadius\":5,\"bubbleMaxRadius\":10,\"bubbleCount\":3,\"bubbleThickness\":1,\"interferenceLineCount\":3,\"fontFamily\":\"kaiti\",\"frameDelay\":300,\"backgroundColor\":\"#ffffff\",\"foregroundColors\":\"\",\"quality\":100,\"textBold\":true}}",
            static (json, options) => Render(JsonSerializer.Deserialize<PlatformCaptchaSettings>(json, options)));
        yield return new HistoryCase("平台配置 logging", "{\"file\":{\"isEnabled\":true,\"fileName\":\"data/logs/{0:yyyyMMdd}_{1}.log\",\"append\":true,\"fileSizeLimitBytes\":10485760,\"maxRollingFiles\":30},\"database\":{\"isEnabled\":true,\"minimumLevel\":\"Information\"},\"elasticSearch\":{\"isEnabled\":false,\"serverUris\":[],\"defaultIndex\":\"adminnet\"},\"monitor\":{\"globalEnabled\":true,\"bahLogLevel\":\"Information\",\"withReturnValue\":true,\"returnValueThreshold\":500,\"jsonBehavior\":\"OnlyJson\",\"jsonIndented\":false,\"useUtcTimestamp\":false}}",
            static (json, options) => Render(JsonHelper.Deserialize<PlatformLoggingSettings>(json, options)));
        yield return new HistoryCase("平台配置 passwordPolicy", "{\"strongPassword\":false,\"passwordStrengthValidation\":\"^(?=.*\\\\d)(?=.*[a-z])(?=.*[A-Z])(?=.*[~@#$%*\\\\-\\u002B=:,?\\\\\\\\\\\\[\\\\]\\\\{\\\\}]).{6,16}$\",\"passwordStrengthValidationMsg\":\"\\u5BC6\\u7801\\u5FC5\\u987B\\u5305\\u542B\\u5927\\u5C0F\\u5199\\u5B57\\u6BCD\\u3001\\u6570\\u5B57\\u548C\\u7279\\u6B8A\\u5B57\\u7B26\\u7684\\u7EC4\\u5408\\uFF0C\\u957F\\u5EA6\\u57286-16\\u4E4B\\u95F4\"}",
            static (json, options) => Render(JsonSerializer.Deserialize<PlatformPasswordPolicySettings>(json, options)));
        yield return new HistoryCase("平台配置 rateLimit", "{\"isEnabled\":true,\"version\":1,\"permitLimit\":20,\"windowSeconds\":1,\"queueLimit\":0}",
            static (json, options) => Render(JsonHelper.Deserialize<PlatformRateLimitSettings>(json, options)),
            static options => JsonHelper.Serialize(PlatformRateLimitConfigProvider.CreateDefaultSettings(), options),
            "{\"isEnabled\":true,\"version\":1,\"permitLimit\":20,\"windowSeconds\":1,\"queueLimit\":0}",
            JsonSerializerOptions.Web);
        // 每次调用生成新的随机签名密钥：同一条样本只构造一次，旧、新实例写出同一个对象
        var jwt = PlatformJwtRuntimeProvider.BuildDefaultSettings();
        yield return new HistoryCase("平台配置 jwt（PascalCase 键）", "{\"ValidateIssuerSigningKey\":true,\"IssuerSigningKey\":\"k\",\"ClockSkew\":5,\"TokenVersion\":1}",
            static (json, options) => Render(JsonSerializer.Deserialize<PlatformJwtSettings>(json, options)),
            options => JsonHelper.Serialize(jwt, options));
        // 内嵌列 JSON（Embedded 写、Foundation 默认读）
        yield return new HistoryCase("内嵌列（字符串 Id，Embedded 写出）", "[{\"Count\":1,\"ItemId\":10001,\"Id\":\"31950207482437\",\"Star\":0}]",
            static (json, options) => Render(JsonSerializer.Deserialize<List<GamePropItem>>(json, options)),
            static options => JsonHelper.Serialize(new List<GamePropItem> { new() { Id = 31950207482437, ItemId = 10001, Count = 1, Star = 0, }, }, options),
            "[{\"Count\":1,\"ItemId\":10001,\"Id\":\"31950207482437\",\"Star\":0}]",
            JsonSerializerOptionsProvider.Embedded);
        yield return new HistoryCase("内嵌列（数字 Id，历史行）", "[{\"Count\":1,\"ItemId\":10001,\"Id\":10001,\"Star\":0}]",
            static (json, options) => Render(JsonHelper.Deserialize<List<GamePropItem>>(json, options)));
        // 订单内容
        yield return new HistoryCase("订单内容 grantSpec", "{\"big\":9007199254740993,\"empty\":{},\"n\":1.5,\"name\":\"奖励<b>&\\\"\",\"nested\":{\"x\":[1,\"a\",null,true]}}",
            static (json, options) => string.Join(";", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, options)!.Select(pair => pair.Key + "=" + pair.Value.GetRawText())));
        yield return new HistoryCase("订单选择 selectionJson", "{\"color\":\"红色&\\\"\",\"size\":\"L<大>\"}",
            static (json, options) => Render(JsonHelper.Deserialize<Dictionary<string, string>>(json, options)));
        yield return new HistoryCase("订单附件（匿名小写属性）", "{\"playerId\":\"3001\",\"AreaId\":1,\"OrderId\":\"PO-<订单>&\\\"\"}");
        // 游标
        yield return new HistoryCase("游标 payload", "{\"Version\":1,\"SnapshotId\":9007199254740993,\"Offset\":7}",
            static (json, options) => Render(JsonHelper.DeserializeFromUtf8Bytes<CursorPayloadContract>(Encoding.UTF8.GetBytes(json), options)));
        // Loki 负载
        yield return new HistoryCase("Loki 负载", "{\"streams\":[{\"stream\":{\"app\":\"admin\",\"env\":\"prod\"},\"values\":[[\"1700000000000000000\",\"{\\\"k\\\":1}\"],[\"1700000000000000001\",\"中文\"]]}]}",
            static (json, options) => Render(JsonSerializer.Deserialize<GrafanaLokiAnalyticsData>(json, options)),
            static options => JsonHelper.Serialize(new GrafanaLokiAnalyticsData
            {
                Streams = { new GrafanaLokiAnalyticsDataStreamsItem { Stream = { ["app"] = "admin", }, Values = { new List<string> { "1700000000000000000", "{\"k\":1}" }, }, }, },
            }, options));
        // Google / Xsolla / TAPD 请求体
        yield return new HistoryCase("Google 请求体", "{\"message\":{\"data\":\"eyJvcmRlcklkIjoiUE8tMSJ9\",\"messageId\":\"msg-1\",\"publishTime\":\"2026-12-19T10:00:00Z\"},\"subscription\":\"projects/p/topics/t\"}",
            static (json, options) => Render(JsonSerializer.Deserialize<GoogleWebHookRequest>(json, options)),
            static options => JsonHelper.Serialize(new GoogleWebHookRequest { Message = new GoogleWebHookInputMessage { Data = "PGQ+", messageId = "m", }, Subscription = "sub", }, options));
        yield return new HistoryCase("Xsolla WebHook 请求体", "{\"notification_type\":\"order_paid\",\"order\":{\"id\":1,\"external_id\":\"PO-1\",\"user\":{\"id\":\"u\",\"name\":\"玩家<名字>\"},\"purchase\":{\"items\":[{\"sku\":\"sku-中文\",\"name\":\"金币\",\"quantity\":2}]}},\"transaction\":{\"id\":1},\"custom_parameters\":{\"x\":1}}",
            static (json, options) => Render(JsonSerializer.Deserialize<XsollaWebHookOrderPaidRequest>(json, options)));
        yield return new HistoryCase("TAPD WebHook 请求体", "{\"workspace_id\":\"w-1\",\"event\":{\"workspace_id\":\"w-1\",\"object_info\":{\"current_owner\":\"o\",\"name\":\"需求<b>\",\"title\":\"标题\"},\"user\":\"u\",\"object_type\":\"story\",\"id\":\"101\",\"timestamp\":1700000000,\"event_key\":\"key\",\"from\":\"from\",\"event_id\":\"e-1\"}}",
            static (json, options) => Render(JsonSerializer.Deserialize<TapdWebHookData>(json, options)));
        // Apple 请求体与 App Store Server 响应
        yield return new HistoryCase("Apple verifyReceipt 请求体", "{\"receipt_data\":\"receipt-data-base64==\",\"exclude_old_transactions\":true}");
        yield return new HistoryCase("App Store Server 历史响应", "{\"revision\":\"rev-1\",\"hasMore\":true,\"bundleId\":\"com.example.game\",\"appAppleId\":9007199254740993,\"environment\":\"Sandbox\",\"signedTransactions\":[\"jws-1\"],\"EXTRA\":null}");
        yield return new HistoryCase("Apple JWS 头", "{\"alg\":\"ES256\",\"x5c\":\"cert\",\"typ\":\"JWT\"}");
        // SES 模板数据
        yield return new HistoryCase("SES 模板数据", "{\"username\":\"玩家<中文>&\\\"\",\"verification_code\":\"654321\",\"expiry_minutes\":\"10\"}",
            static (json, options) => Render(JsonSerializer.Deserialize<TemplateDataContract>(json, options)),
            static options => JsonSerializer.Serialize(new TemplateDataContract { Username = "玩家<中文>&\"", VerificationCode = "654321", ExpiryMinutes = "10", }, options));
        // 范围 JSON 与迁移归类文件
        yield return new HistoryCase("范围 JSON（scopes）", "[\"package-report\",\"范围 <b>&\\\"\"]",
            static (json, options) => Render(JsonSerializer.Deserialize<List<string>>(json, options)));
        yield return new HistoryCase("迁移归类文件", "{\"files\":[{\"fileId\":1,\"fileScope\":\"Application\",\"sourceModule\":\"avatar\",\"ownerUserId\":null,\"applicationId\":7},{\"fileId\":2,\"fileScope\":\"Self\",\"sourceModule\":\"signature\",\"ownerUserId\":9007199254740993,\"applicationId\":null},{\"fileId\":3,\"fileScope\":\"Platform\",\"sourceModule\":\"file\"}]}",
            static (json, options) => Render(JsonHelper.Deserialize<List<ScopeEntryContract>>(json, options)));
        // 文件类型白名单
        yield return new HistoryCase("文件类型白名单", "[\"image/png\",\"应用/中文\"]",
            static (json, options) => Render(JsonHelper.Deserialize<List<string>>(json, options)));
        // 渠道支付 ConfigJson 与对象存储 ConfigJson
        yield return new HistoryCase("渠道支付 ConfigJson（PascalCase）", "{\"XsollaPaymentMerchantId\":1,\"XsollaPaymentProjectId\":7,\"XsollaPaymentApiKey\":\"key<>&'\"}",
            static (json, options) => Render(JsonSerializer.Deserialize(json, typeof(XsollaPayOptionSetting), options), typeof(XsollaPayOptionSetting)));
        yield return new HistoryCase("渠道支付 ConfigJson（camelCase）", "{\"xsollaPaymentMerchantId\":1,\"xsollaPaymentProjectId\":\"7\",\"xsollaPaymentApiKey\":\"key\"}",
            static (json, options) => Render(JsonHelper.Deserialize(json, typeof(XsollaPayOptionSetting), options), typeof(XsollaPayOptionSetting)));
        yield return new HistoryCase("渠道支付 ConfigJson（本地镜像）", PaymentConfigProtocolTests.HistoricalJson,
            static (json, options) => Render(PaymentConfigProtocolTests.Read(json, options)));
        yield return new HistoryCase("对象存储 ConfigJson", "{\"BucketName\":\"ali-bucket\",\"AccessKeyId\":\"ak\",\"PublicBaseUrl\":\"https://cdn.example.com\",\"Region\":\"cn-hangzhou\"}",
            static (json, options) => Render(JsonSerializer.Deserialize<StorageConfigContract>(json, options)));
        yield return new HistoryCase("对象存储 ConfigJson（小写键）", "{\"bucketname\":\"lower-bucket\",\"publicbaseurl\":\"https://cdn.example.com\"}",
            static (json, options) => Render(JsonSerializer.Deserialize<StorageConfigContract>(json, options)));
        // 迁移报告（PlainIndented 写出）
        yield return new HistoryCase("迁移报告", "{\"Mode\":\"verify\",\"ApplicationId\":1300000000001,\"Classification\":\"known\",\"CanSwitch\":true,\"Committed\":false}",
            static (json, options) => JsonSerializer.Deserialize<JsonElement>(json, options).GetRawText(),
            static options => JsonHelper.Serialize(new OwnershipMigrationReport { Mode = "verify", ApplicationId = 1300000000001, CanSwitch = true, }, options));
    }

    private sealed class ReaderCase
    {
        public ReaderCase(string name, Func<string?, JsonSerializerOptions, string?> read)
        {
            Name = name;
            Read = read;
        }

        public string Name { get; }

        public Func<string?, JsonSerializerOptions, string?> Read { get; }
    }

    private static readonly ReaderCase[] Readers =
    {
        new("JsonElement", static (json, options) => JsonSerializer.Deserialize<JsonElement>(json!, options).GetRawText()),
        new("SampleContract", static (json, options) => Render(JsonSerializer.Deserialize<SampleContract>(json!, options))),
        new("SampleContract（Type 重载）", static (json, options) => Render(JsonSerializer.Deserialize(json!, typeof(SampleContract), options), typeof(SampleContract))),
        new("List<long>", static (json, options) => Render(JsonSerializer.Deserialize<List<long>>(json!, options))),
        new("Dictionary<string, JsonElement>", static (json, options) => string.Join(";", (JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json!, options) ?? new Dictionary<string, JsonElement>()).Select(pair => pair.Key + "=" + pair.Value.GetRawText()))),
        new("Dictionary<string, string>", static (json, options) => Render(JsonSerializer.Deserialize<Dictionary<string, string>>(json!, options))),
        new("string", static (json, options) => Render(JsonSerializer.Deserialize<string>(json!, options))),
        new("long", static (json, options) => JsonSerializer.Deserialize<long>(json!, options).ToString(CultureInfo.InvariantCulture)),
        new("int?", static (json, options) => JsonSerializer.Deserialize<int?>(json!, options)?.ToString(CultureInfo.InvariantCulture)),
        new("DayOfWeek", static (json, options) => JsonSerializer.Deserialize<DayOfWeek>(json!, options).ToString()),
        new("DateTime", static (json, options) => JsonSerializer.Deserialize<DateTime>(json!, options).ToString("O", CultureInfo.InvariantCulture)),
        new("double", static (json, options) => JsonSerializer.Deserialize<double>(json!, options).ToString("R", CultureInfo.InvariantCulture)),
        new("object", static (json, options) => DescribeBoxed(JsonSerializer.Deserialize<object>(json!, options))),
        new("JsonHelper SampleContract", static (json, options) => Render(JsonHelper.Deserialize<SampleContract>(json!, options))),
        new("JsonHelper List<long>", static (json, options) => Render(JsonHelper.Deserialize<List<long>>(json!, options))),
        new("JsonHelper Type 重载", static (json, options) => Render(JsonHelper.Deserialize(json!, typeof(SampleContract), options), typeof(SampleContract))),
        new("JsonHelper FromUtf8Bytes", static (json, options) => Render(JsonHelper.DeserializeFromUtf8Bytes<SampleContract>(Encoding.UTF8.GetBytes(json!), options))),
    };

    private sealed class HistoryCase
    {
        public HistoryCase(string name, string json, Func<string, JsonSerializerOptions, string?>? typedRead = null, Func<JsonSerializerOptions, string>? write = null, string? pinnedWrite = null, JsonSerializerOptions? pinnedFor = null)
        {
            Name = name;
            Json = json;
            TypedRead = typedRead;
            Write = write;
            PinnedWrite = pinnedWrite;
            PinnedFor = pinnedFor;
        }

        public string Name { get; }

        public string Json { get; }

        public Func<string, JsonSerializerOptions, string?>? TypedRead { get; }

        public Func<JsonSerializerOptions, string>? Write { get; }

        /// <summary>改动前实际写出该字节的选项实例；固定值只对它的新归宿断言。</summary>
        public string? PinnedWrite { get; }

        public JsonSerializerOptions? PinnedFor { get; }
    }

    #endregion

    #region 对照工具

    internal sealed class OptionPair
    {
        public OptionPair(string key, string origin, string destination, Func<JsonSerializerOptions> legacy, Func<JsonSerializerOptions> current)
        {
            Key = key;
            Origin = origin;
            Destination = destination;
            Legacy = legacy;
            Current = current;
        }

        public string Key { get; }

        public string Origin { get; }

        public string Destination { get; }

        public Func<JsonSerializerOptions> Legacy { get; }

        public Func<JsonSerializerOptions> Current { get; }
    }

    internal static OptionPair Find(string key)
    {
        return Registry.Single(pair => pair.Key == key);
    }

    private static void CompareOutcomes(OptionPair pair, string label, Func<JsonSerializerOptions, string?> action)
    {
        var expected = Outcome(() => action(pair.Legacy()));
        var actual = Outcome(() => action(pair.Current()));
        Assert.True(string.Equals(expected, actual, StringComparison.Ordinal),
            pair.Key + " " + pair.Origin + " → " + pair.Destination + " / " + label + "\n旧实例: " + expected + "\n新实例: " + actual);
    }

    /// <summary>把一次调用折叠成可比对的文本：返回 null、返回值，或异常类型（判据只比较异常类型）。</summary>
    private static string Outcome(Func<string?> action)
    {
        try
        {
            var value = action();
            return value is null ? "<返回 null>" : "返回 " + value;
        }
        catch (Exception exception)
        {
            return "抛出 " + exception.GetType().FullName;
        }
    }

    private static string Render<T>(T? value)
    {
        return Render(value, typeof(T));
    }

    /// <summary>用测试自用的渲染选项按声明类型回写，得到与被测选项无关的结果文本。</summary>
    private static string Render(object? value, Type type)
    {
        return value is null ? "<null>" : JsonSerializer.Serialize(value, type, RenderOptions);
    }

    private static string DescribeBoxed(object? value)
    {
        return value switch
        {
            null => "<null>",
            JsonElement element => "JsonElement:" + element.GetRawText(),
            _ => value!.GetType().FullName + ":" + Render(value, value!.GetType()),
        };
    }

    private static string Show(string? json)
    {
        return json is null ? "null" : "\"" + json.Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
    }

    private static void WarmUp(JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(new { WarmUp = 1, }, options);
        JsonSerializer.Deserialize<JsonElement>("{\"WarmUp\":1}", options);
    }

    private static void AssertSameSnapshot(JsonSerializerOptions legacy, JsonSerializerOptions current, string context)
    {
        foreach (var name in ExpectedPropertyNames)
        {
            if (name == "IsReadOnly")
            {
                continue;
            }

            var expected = ReadProperty(legacy, name);
            var actual = ReadProperty(current, name);
            Assert.True(string.Equals(expected, actual, StringComparison.Ordinal), context + " 属性 " + name + " 不同\n旧实例: " + expected + "\n新实例: " + actual);
        }

        // IsReadOnly 按判据归一：旧实例首次使用后才被锁定，共享实例必须始终只读
        Assert.True(current.IsReadOnly, context + " 共享实例必须只读");
    }

    private static string ReadProperty(JsonSerializerOptions options, string name)
    {
        var property = typeof(JsonSerializerOptions).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!;
        try
        {
            return Snapshot(name, property.GetValue(options));
        }
        catch (Exception exception)
        {
            return "读取抛出 " + exception.GetType().FullName;
        }
    }

    private static string Snapshot(string name, object? value)
    {
        switch (name)
        {
            case "Converters":
                return "converters=[" + string.Join(",", ((IList<JsonConverter>)value!).Select(converter => converter.GetType().FullName)) + "]";
            case "TypeInfoResolver":
                return DescribeResolver((IJsonTypeInfoResolver?)value);
            case "TypeInfoResolverChain":
                return "chain=[" + string.Join(",", ((IList<IJsonTypeInfoResolver>)value!).Select(DescribeResolver)) + "]";
            case "Encoder":
                return DescribeEncoder((JavaScriptEncoder?)value);
            case "ReferenceHandler":
                return DescribeReferenceHandler((ReferenceHandler?)value);
            case "PropertyNamingPolicy":
            case "DictionaryKeyPolicy":
                return DescribeNamingPolicy((JsonNamingPolicy?)value);
            default:
                return value?.ToString() ?? "<null>";
        }
    }

    private static IJsonTypeInfoResolver ReadReflectionDefaultResolver()
    {
        var type = typeof(DefaultJsonTypeInfoResolver);
        var value = type.GetProperty("DefaultInstance", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
                    ?? type.GetField("DefaultInstance", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        return (IJsonTypeInfoResolver)value!;
    }

    private static string DescribeResolver(IJsonTypeInfoResolver? resolver)
    {
        if (resolver is null)
        {
            return "<null>";
        }

        if (ReferenceEquals(resolver, ReflectionDefaultResolver))
        {
            return "DefaultJsonTypeInfoResolver.DefaultInstance";
        }

        if (resolver is DefaultJsonTypeInfoResolver defaultResolver)
        {
            var modifiers = defaultResolver.Modifiers.Select(modifier => modifier.Method.DeclaringType?.FullName + "::" + modifier.Method.Name);
            return "DefaultJsonTypeInfoResolver 修饰器=[" + string.Join(",", modifiers) + "]";
        }

        if (resolver is IList<IJsonTypeInfoResolver> chain)
        {
            return "chain=[" + string.Join(",", chain.Select(DescribeResolver)) + "]";
        }

        return resolver.GetType().FullName + "（其他实例）";
    }

    private static string DescribeEncoder(JavaScriptEncoder? encoder)
    {
        if (encoder is null)
        {
            return "<默认编码器>";
        }

        if (ReferenceEquals(encoder, JavaScriptEncoder.UnsafeRelaxedJsonEscaping))
        {
            return "JavaScriptEncoder.UnsafeRelaxedJsonEscaping";
        }

        if (ReferenceEquals(encoder, JavaScriptEncoder.Default))
        {
            return "JavaScriptEncoder.Default";
        }

        if (ReferenceEquals(encoder, UnicodeJsonEncoder.Singleton))
        {
            return "UnicodeJsonEncoder.Singleton";
        }

        return encoder.GetType().FullName + "（其他实例）";
    }

    private static string DescribeReferenceHandler(ReferenceHandler? handler)
    {
        if (handler is null)
        {
            return "<null>";
        }

        if (ReferenceEquals(handler, ReferenceHandler.IgnoreCycles))
        {
            return "ReferenceHandler.IgnoreCycles";
        }

        if (ReferenceEquals(handler, ReferenceHandler.Preserve))
        {
            return "ReferenceHandler.Preserve";
        }

        return handler.GetType().FullName + "（其他实例）";
    }

    private static string DescribeNamingPolicy(JsonNamingPolicy? policy)
    {
        if (policy is null)
        {
            return "<null>";
        }

        if (ReferenceEquals(policy, JsonNamingPolicy.CamelCase))
        {
            return "JsonNamingPolicy.CamelCase";
        }

        if (ReferenceEquals(policy, JsonNamingPolicy.SnakeCaseLower))
        {
            return "JsonNamingPolicy.SnakeCaseLower";
        }

        if (ReferenceEquals(policy, JsonNamingPolicy.KebabCaseLower))
        {
            return "JsonNamingPolicy.KebabCaseLower";
        }

        return policy.GetType().FullName + "（其他实例）";
    }

    #endregion

    #region 源码守护

    private static IEnumerable<string> ProductionSources(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var segments = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Contains("bin") || segments.Contains("obj") || segments.Contains("GameFrameX.Core.Tests"))
            {
                continue;
            }

            yield return file;
        }
    }

    private static string ToRelative(string root, string file)
    {
        return Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
    }

    private static bool IsJsonSerializerOptionsCreation(SyntaxNode node, out string kind)
    {
        kind = string.Empty;
        if (node is ObjectCreationExpressionSyntax creation && IsJsonSerializerOptionsTypeName(creation.Type.ToString()))
        {
            kind = "new JsonSerializerOptions";
            return true;
        }

        if (node is not ImplicitObjectCreationExpressionSyntax implicitCreation)
        {
            return false;
        }

        // 目标类型 new：先看语法上的声明位置（字段 / 属性 / 变量 / 参数 / 返回类型），声明类型是别的类型就不是选项实例
        foreach (var ancestor in implicitCreation.Ancestors())
        {
            var declared = ancestor switch
            {
                VariableDeclarationSyntax variable => variable.Type.ToString(),
                ParameterSyntax { Type: not null } parameter => parameter.Type.ToString(),
                PropertyDeclarationSyntax property => property.Type.ToString(),
                MethodDeclarationSyntax method => method.ReturnType.ToString(),
                LocalFunctionStatementSyntax localFunction => localFunction.ReturnType.ToString(),
                _ => string.Empty,
            };
            if (declared.Length > 0)
            {
                var isOptions = IsJsonSerializerOptionsTypeName(declared);
                kind = isOptions ? "new()（声明类型为 JsonSerializerOptions）" : string.Empty;
                return isOptions;
            }

            if (ancestor is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or FieldDeclarationSyntax or PropertyDeclarationSyntax or CompilationUnitSyntax)
            {
                break;
            }
        }

        // 实参位置的目标类型 new：没有声明位置可依据，按初始化器成员名或实参内容判定
        var text = implicitCreation.ToString();
        var initializer = implicitCreation.Initializer?.ToString() ?? string.Empty;
        if (JsonSerializerOptionsInitializerMembers.Any(member => initializer.Contains(member, StringComparison.Ordinal))
            || text.Contains("JsonHelper.DefaultOptions", StringComparison.Ordinal)
            || text.Contains("JsonSerializerDefaults.", StringComparison.Ordinal))
        {
            kind = "new(...)（按初始化器或实参判定为 JsonSerializerOptions）";
            return true;
        }

        return false;
    }

    private static bool IsJsonSerializerOptionsTypeName(string typeName)
    {
        var segments = typeName.Split('.');
        return segments.Length > 0 && segments[^1] == "JsonSerializerOptions";
    }

    private static bool IsInsideMethodBody(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case FieldDeclarationSyntax:
                case PropertyDeclarationSyntax:
                case EventFieldDeclarationSyntax:
                case EnumMemberDeclarationSyntax:
                case AttributeListSyntax:
                    return false;
                case BaseMethodDeclarationSyntax:
                case LocalFunctionStatementSyntax:
                case AccessorDeclarationSyntax:
                case CompilationUnitSyntax:
                case ArrowExpressionClauseSyntax:
                    // 表达式体成员与 lambda 每次访问 / 调用都会重新求值，等同方法体内创建
                    return true;
            }
        }

        return false;
    }

    /// <summary>GameFrameX.Admin.Unified.slnx 所在的目录（生产代码的根，测试工程在其下的 GameFrameX.Core.Tests）。</summary>
    private static string SolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Solution root not found from " + AppContext.BaseDirectory);
    }

    #endregion

    [Fact]
    public void HistoricalStringArray_PreservesTypeOrderAndBytes()
    {
        var values = Assert.IsType<string[]>(Payloads().Single(item => item.Name == "string[] 含 null 与空串").Value);
        Assert.Equal(PaymentConfigProtocolTests.HistoricalBytes(1), JsonHelper.SerializeToUtf8Bytes(values, JsonSerializerOptions.Default));
    }
}
