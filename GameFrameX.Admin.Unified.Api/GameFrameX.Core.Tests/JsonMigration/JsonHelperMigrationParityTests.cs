using System.Text;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.JsonMigration;

/// <summary>
/// C422 对照测试：同样的输入、同样的选项下比较 <c>JsonHelper</c> 与 <c>System.Text.Json.JsonSerializer</c> 直接调用，
/// 并钉住 JsonHelper 的三处边界（null 值抛 ArgumentNullException、空串与空白输入抛 ArgumentException、"null" 字面量两边都返回 null）
/// 以及声明类型陷阱。这是防止以后有人误用 JsonHelper（丢掉选项、传接口声明类型、传可能为空/空白的输入）的回归网。
/// 判定依据：GameFrameX.Foundation.Json 4.1.1 的反编译实现。
/// </summary>
public sealed class JsonHelperMigrationParityTests
{
    private static readonly JsonSerializerOptions WireLikeOptions = new(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly JsonSerializerOptions SnakeLikeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions WebLikeOptions = new(JsonSerializerDefaults.Web);

    private static readonly string[] OptionNames = { "System.Text.Json 默认", "Foundation 默认", "Foundation 格式化", "履约线缆样式", "snake_case 线缆样式", "Web 默认" };

    private static JsonSerializerOptions[] OptionSets()
    {
        return new[] { JsonSerializerOptions.Default, JsonHelper.DefaultOptions, JsonHelper.FormatOptions, WireLikeOptions, SnakeLikeOptions, WebLikeOptions };
    }

    public static IEnumerable<object[]> AllOptions()
    {
        return OptionSets().Select((options, index) => new object[] { OptionNames[index], options, });
    }

    [Theory]
    [MemberData(nameof(AllOptions))]
    public void Serialize_SameOptions_ProduceIdenticalBytes_ForEachDeclaredType(string optionName, JsonSerializerOptions options)
    {
        foreach (var sample in Samples())
        {
            var direct = Outcome(() => sample.Direct(options));
            var helper = Outcome(() => JsonHelper.Serialize(sample.Value, options));
            Assert.True(direct == helper, optionName + " / " + sample.Name + "\n直接调用: " + direct + "\nJsonHelper: " + helper);

            if (sample.Value is string[] strings)
                { Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(strings, options), JsonHelper.SerializeToUtf8Bytes(sample.Value, options)); }

            var directBytes = direct;
            var helperBytes = Outcome(() => Encoding.UTF8.GetString(JsonHelper.SerializeToUtf8Bytes(sample.Value, options)));
            Assert.True(directBytes == helperBytes, optionName + " / " + sample.Name + "（字节重载与直接调用的 UTF-8 文本比较）\n直接调用: " + directBytes + "\nJsonHelper: " + helperBytes);
        }
    }

    [Theory]
    [MemberData(nameof(AllOptions))]
    public async Task SerializeAsync_SameOptions_ProduceIdenticalBytes(string optionName, JsonSerializerOptions options)
    {
        var value = new Sample { Id = 7, Name = "中文<b>", Ids = new List<long> { 1, 9007199254740993 }, Day = DayOfWeek.Friday, At = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc), Inner = new Nested { Note = "备注", Amount = 12.34m, }, };
        using (var directStream = new MemoryStream())
        {
            await JsonSerializer.SerializeAsync(directStream, value, options);
            using (var helperStream = new MemoryStream())
            {
                await JsonHelper.SerializeAsync(helperStream, value, options);
                Assert.True(directStream.ToArray().AsSpan().SequenceEqual(helperStream.ToArray()), optionName + "：SerializeAsync 字节不同");
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllOptions))]
    public void Deserialize_SameOptions_ProduceEqualResults(string optionName, JsonSerializerOptions options)
    {
        const string objectJson = "{\"Id\":3,\"Name\":\"名字<&\",\"Ids\":[1,9007199254740993],\"Day\":1,\"At\":\"2026-12-19T01:02:03Z\",\"Inner\":{\"Note\":\"n\",\"Amount\":12.34}}";
        const string stringAmountJson = "{\"Id\":3,\"Inner\":{\"Amount\":\"12.34\"}}";
        const string dictionaryJson = "{\"a\":{\"x\":1},\"b\":[true,null,\"中文\"]}";
        AssertSameRead(objectJson, options, optionName, (Sample? sample) => sample is null ? "null" : JsonSerializer.Serialize(sample, options));
        // 数字以字符串出现：只有允许从字符串读数字的选项能读入，其余两边都抛同型异常
        AssertSameRead(stringAmountJson, options, optionName, (Sample? sample) => sample is null ? "null" : JsonSerializer.Serialize(sample, options));
        AssertSameRead(dictionaryJson, options, optionName, (Dictionary<string, JsonElement>? dictionary) => dictionary is null ? "null" : string.Join(";", dictionary.Select(pair => pair.Key + "=" + pair.Value.GetRawText())));
        AssertSameRead("[1,\"2\",9007199254740993]", options, optionName, (List<long>? list) => list is null ? "null" : string.Join(",", list));
        AssertSameRead(dictionaryJson, options, optionName, (JsonElement element) => element.GetRawText());
        AssertSameRead("\"中文\\u4e2d\"", options, optionName, (string? text) => text ?? "null");
        AssertSameRead("\"2026-12-19T01:02:03Z\"", options, optionName, (DateTime at) => at.ToString("O", CultureInfo.InvariantCulture));
        AssertSameRead("1", options, optionName, (DayOfWeek day) => day.ToString());
        AssertSameRead("null", options, optionName, (Sample? sample) => sample is null ? "null" : JsonSerializer.Serialize(sample, options));
        AssertSameRead("null", options, optionName, (JsonElement element) => element.ValueKind.ToString());

        var directType = Outcome(() => JsonSerializer.Serialize(JsonSerializer.Deserialize(objectJson, typeof(Sample), options), typeof(object), options));
        var helperType = Outcome(() => JsonSerializer.Serialize(JsonHelper.Deserialize(objectJson, typeof(Sample), options), typeof(object), options));
        Assert.True(directType == helperType, optionName + "：Type 重载反序列化结果不同\n直接调用: " + directType + "\nJsonHelper: " + helperType);
    }

    [Fact]
    public void NullValue_JsonHelperThrowsWhileDirectCallWritesNullLiteral()
    {
        foreach (var options in OptionSets())
        {
            Assert.Throws<ArgumentNullException>(() => JsonHelper.Serialize(null, options));
            Assert.Throws<ArgumentNullException>(() => JsonHelper.SerializeToUtf8Bytes(null, options));
            Assert.Equal("null", JsonSerializer.Serialize((object?)null, options));
            Assert.Equal("null", Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes((object?)null, options)));
        }

        Assert.Throws<ArgumentNullException>(() => JsonHelper.Serialize(null));
        Assert.Throws<ArgumentNullException>(() => JsonHelper.SerializeToUtf8Bytes(null));
        Assert.Equal("null", JsonSerializer.Serialize((object?)null));
    }

    [Fact]
    public void EmptyOrWhitespaceInput_JsonHelperThrowsArgumentExceptionWhileDirectCallThrowsJsonException()
    {
        foreach (var options in OptionSets())
        {
            Assert.Throws<ArgumentNullException>(() => JsonHelper.Deserialize<Sample>(null!, options));
            Assert.Throws<ArgumentNullException>(() => JsonSerializer.Deserialize<Sample>((string)null!, options));
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<Sample>(string.Empty, options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>(string.Empty, options));
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<Sample>("   ", options));
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<Sample>("\t\r\n", options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>("   ", options));

            Assert.Throws<ArgumentNullException>(() => JsonHelper.Deserialize(null!, typeof(Sample), options));
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize(string.Empty, typeof(Sample), options));
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize(" ", typeof(Sample), options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(string.Empty, typeof(Sample), options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(" ", typeof(Sample), options));
        }

        // 无选项重载同样先做输入校验
        Assert.Throws<ArgumentNullException>(() => JsonHelper.Deserialize<Sample>(null!));
        Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<Sample>(string.Empty));
        Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<Sample>(" "));
    }

    [Fact]
    public void NullLiteral_BothSidesReturnNull()
    {
        foreach (var options in OptionSets())
        {
            Assert.Null(JsonHelper.Deserialize<Sample>("null", options));
            Assert.Null(JsonSerializer.Deserialize<Sample>("null", options));
            Assert.Null(JsonHelper.Deserialize("null", typeof(Sample), options));
            Assert.Null(JsonSerializer.Deserialize("null", typeof(Sample), options));
            Assert.Equal(JsonValueKind.Null, JsonHelper.Deserialize<JsonElement>("null", options).ValueKind);
            Assert.Equal(JsonValueKind.Null, JsonSerializer.Deserialize<JsonElement>("null", options).ValueKind);
            var directNumber = Outcome(() => JsonSerializer.Deserialize<int>("null", options).ToString(CultureInfo.InvariantCulture));
            var helperNumber = Outcome(() => JsonHelper.Deserialize<int>("null", options).ToString(CultureInfo.InvariantCulture));
            Assert.True(directNumber == helperNumber && directNumber.StartsWith("THROWS:", StringComparison.Ordinal), "值类型的 null 字面量两边都应抛 JsonException");
        }

        Assert.Null(JsonHelper.Deserialize<Sample>("null"));
        Assert.Null(JsonSerializer.Deserialize<Sample>("null"));
    }

    [Fact]
    public void InvalidJson_BothSidesThrowJsonException()
    {
        foreach (var options in OptionSets())
        {
            Assert.Throws<JsonException>(() => JsonHelper.Deserialize<Sample>("{", options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>("{", options));
            Assert.Throws<JsonException>(() => JsonHelper.Deserialize<Sample>("not-json", options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>("not-json", options));
        }

        // 非法 JSON 且含 NaN 字样：默认选项重载会预处理重试，但失败后仍抛 JsonException，与直接调用同型
        Assert.Throws<JsonException>(() => JsonHelper.Deserialize<Sample>("{\"Id\":NaN}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>("{\"Id\":NaN}"));
    }

    [Fact]
    public void Utf8BytesOverload_KeepsDirectBehaviourForEmptyWhitespaceAndNullLiteral()
    {
        var options = JsonSerializerOptions.Default;
        foreach (var text in new[] { string.Empty, "  ", "null", "{\"Id\":1}", "{" })
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var direct = Outcome(() => JsonSerializer.Deserialize<Sample>(bytes, options)?.Id.ToString() ?? "null");
            var helper = Outcome(() => JsonHelper.DeserializeFromUtf8Bytes<Sample>(bytes, options)?.Id.ToString() ?? "null");
            Assert.Equal(direct, helper);
        }

        // byte[] 为 null 时两边不同：JsonHelper 抛 ArgumentNullException，直接调用抛 JsonException。迁移该重载前必须证明输入非 null。
        Assert.Throws<ArgumentNullException>(() => JsonHelper.DeserializeFromUtf8Bytes<Sample>(null!, options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Sample>((byte[]?)null, options));
    }

    [Fact]
    public void DeclaredType_ObjectSealedOrRuntimeMatch_AreEquivalentButInterfaceDeclaredIsNot()
    {
        IShape shape = new Shape { Sku = "sku-1", Extra = "extra", };
        var direct = JsonSerializer.Serialize(shape, JsonSerializerOptions.Default);
        var runtime = JsonHelper.Serialize(shape, JsonSerializerOptions.Default);
        Assert.Equal("{\"Sku\":\"sku-1\"}", direct);
        Assert.Equal("{\"Sku\":\"sku-1\",\"Extra\":\"extra\"}", runtime);

        // 按运行时类型取契约的直接调用与 JsonHelper 的 object 重载等价
        Assert.Equal(JsonSerializer.Serialize(shape, shape.GetType(), JsonSerializerOptions.Default), JsonHelper.Serialize(shape, JsonSerializerOptions.Default));

        object declaredAsObject = shape;
        Assert.Equal(JsonSerializer.Serialize(declaredAsObject, JsonSerializerOptions.Default), JsonHelper.Serialize(declaredAsObject, JsonSerializerOptions.Default));
        var sealedShape = new Shape { Sku = "sku-2", Extra = "extra-2", };
        Assert.Equal(JsonSerializer.Serialize(sealedShape, JsonSerializerOptions.Default), JsonHelper.Serialize(sealedShape, JsonSerializerOptions.Default));
    }

    [Fact]
    public void DictionaryInterfaceDeclared_ProducesTheSameBytesAsRuntimeType()
    {
        IDictionary<string, string> parameters = new Dictionary<string, string> { ["appId"] = "wx-中文", ["timeStamp"] = "1700000000", ["paySign"] = "SIGN==", ["nil"] = null!, };
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(parameters, JsonSerializerOptions.Default),
            JsonHelper.SerializeToUtf8Bytes(parameters, JsonSerializerOptions.Default));
        Assert.Equal(JsonSerializer.Serialize(parameters, JsonSerializerOptions.Default), JsonHelper.Serialize(parameters, JsonSerializerOptions.Default));
        Assert.Equal(JsonSerializer.Serialize(parameters, parameters.GetType(), JsonSerializerOptions.Default), JsonHelper.Serialize(parameters, JsonSerializerOptions.Default));
        Assert.Equal(PaymentConfigProtocolTests.HistoricalBytes(0), JsonHelper.SerializeToUtf8Bytes(parameters, JsonSerializerOptions.Default));
    }

    [Fact]
    public void OptionsMustBePassedExplicitly_DefaultOverloadsDifferFromSystemTextJsonDefault()
    {
        var value = new { Name = (string?)null, Day = DayOfWeek.Monday, Title = "中文", Amount = 12.5, };
        Assert.Equal("{\"Name\":null,\"Day\":1,\"Title\":\"\\u4E2D\\u6587\",\"Amount\":12.5}", JsonSerializer.Serialize(value));
        Assert.Equal("{\"Day\":\"Monday\",\"Title\":\"中文\",\"Amount\":12.5}", JsonHelper.Serialize(value));
        Assert.NotEqual(JsonSerializer.Serialize(value), JsonHelper.Serialize(value));
        // 显式传 System.Text.Json 默认选项才是等价写法
        Assert.Equal(JsonSerializer.Serialize(value), JsonHelper.Serialize(value, JsonSerializerOptions.Default));
    }

    /// <summary>一个待比较的样本：Direct 以样本的声明类型调用直接重载（泛型按编译期类型推断），Value 以 object 传给 JsonHelper。</summary>
    private sealed class SampleCase
    {
        public string Name { get; init; } = string.Empty;

        public object Value { get; init; } = new object();

        public Func<JsonSerializerOptions, string> Direct { get; init; } = static _ => string.Empty;
    }

    private static IEnumerable<SampleCase> Samples()
    {
        object declaredAsObject = new Sample { Id = 1, Name = "中文<b>&\"", Ids = new List<long> { 1, 9007199254740993 }, Day = DayOfWeek.Monday, At = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc), Inner = new Nested { Note = (string?)null, Amount = 12.34m, }, };
        yield return new SampleCase { Name = "object 声明（运行时 Sample）", Value = declaredAsObject, Direct = options => JsonSerializer.Serialize(declaredAsObject, options), };
        var anonymous = new { Schema = 1, Title = "履约<通知>&\"", Nullable = (string?)null, Big = 9007199254740993, Flag = true, Tags = new[] { "a", "中文", }, };
        yield return new SampleCase { Name = "匿名类型", Value = anonymous, Direct = options => JsonSerializer.Serialize(anonymous, options), };
        string[] stringArray = { "appId", "wx-中文\"<b>&", null!, "", };
        yield return new SampleCase { Name = "string[]", Value = stringArray, Direct = options => JsonSerializer.Serialize(stringArray, options), };
        List<long> longList = new() { 1, 9007199254740993, -5, 0, };
        yield return new SampleCase { Name = "List<long>", Value = longList, Direct = options => JsonSerializer.Serialize(longList, options), };
        JsonElement element = JsonSerializer.SerializeToElement(new { a = 1, b = "<中文>", c = new[] { 1.5, true, (object?)null, }, d = "\\\"\n\t" });
        yield return new SampleCase { Name = "JsonElement", Value = element, Direct = options => JsonSerializer.Serialize(element, options), };
        JsonNode node = JsonNode.Parse("{\"a\":1,\"b\":\"中文\",\"c\":[1,null,true]}")!;
        yield return new SampleCase { Name = "JsonNode", Value = node, Direct = options => JsonSerializer.Serialize(node, options), };
        const string text = "中文\"<b>&\\\n";
        yield return new SampleCase { Name = "string", Value = text, Direct = options => JsonSerializer.Serialize(text, options), };
        Dictionary<string, object> dictionary = new() { ["k"] = 1, ["nested"] = new Dictionary<string, string> { ["x"] = "y<", }, ["nil"] = null!, ["element"] = element, };
        yield return new SampleCase { Name = "Dictionary<string, object>", Value = dictionary, Direct = options => JsonSerializer.Serialize(dictionary, options), };
        const int number = 42;
        yield return new SampleCase { Name = "int", Value = number, Direct = options => JsonSerializer.Serialize(number, options), };
        const long big = 9007199254740993;
        yield return new SampleCase { Name = "long", Value = big, Direct = options => JsonSerializer.Serialize(big, options), };
        const decimal money = 12.34m;
        yield return new SampleCase { Name = "decimal", Value = money, Direct = options => JsonSerializer.Serialize(money, options), };
        const double ratio = 0.5;
        yield return new SampleCase { Name = "double", Value = ratio, Direct = options => JsonSerializer.Serialize(ratio, options), };
        var utc = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc);
        yield return new SampleCase { Name = "DateTime", Value = utc, Direct = options => JsonSerializer.Serialize(utc, options), };
        var offset = new DateTimeOffset(2026, 12, 19, 1, 2, 3, TimeSpan.FromHours(8));
        yield return new SampleCase { Name = "DateTimeOffset", Value = offset, Direct = options => JsonSerializer.Serialize(offset, options), };
        var guid = new Guid("00000000-0000-4000-8000-000000000001");
        yield return new SampleCase { Name = "Guid", Value = guid, Direct = options => JsonSerializer.Serialize(guid, options), };
        const DayOfWeek day = DayOfWeek.Monday;
        yield return new SampleCase { Name = "枚举", Value = day, Direct = options => JsonSerializer.Serialize(day, options), };
        int? nullable = 7;
        yield return new SampleCase { Name = "Nullable<int> 有值", Value = nullable, Direct = options => JsonSerializer.Serialize(nullable, options), };
        var sample = new Sample { Id = 7, Name = "样本", Ids = new List<long> { 1, 9007199254740993 }, Day = DayOfWeek.Friday, At = new DateTime(2026, 12, 19, 1, 2, 3, DateTimeKind.Utc), Inner = new Nested { Note = "备注", Amount = 12.34m, }, };
        yield return new SampleCase { Name = "密封类 Sample", Value = sample, Direct = options => JsonSerializer.Serialize(sample, options), };
        var wire = new WireShape { Code = 200, Message = "消息<&\"", Granted = (bool?)null, CommittedAt = 1700000000, };
        yield return new SampleCase { Name = "线缆样例 WireShape", Value = wire, Direct = options => JsonSerializer.Serialize(wire, options), };
        byte[] bytes = { 1, 2, 3, 255, };
        yield return new SampleCase { Name = "byte[]", Value = bytes, Direct = options => JsonSerializer.Serialize(bytes, options), };
        var empty = new { };
        yield return new SampleCase { Name = "空匿名对象", Value = empty, Direct = options => JsonSerializer.Serialize(empty, options), };
        const double notANumber = double.NaN;
        yield return new SampleCase { Name = "double.NaN", Value = notANumber, Direct = options => JsonSerializer.Serialize(notANumber, options), };
        const double infinity = double.PositiveInfinity;
        yield return new SampleCase { Name = "double.PositiveInfinity", Value = infinity, Direct = options => JsonSerializer.Serialize(infinity, options), };
        const float singleNotANumber = float.NaN;
        yield return new SampleCase { Name = "float.NaN", Value = singleNotANumber, Direct = options => JsonSerializer.Serialize(singleNotANumber, options), };
    }

    private static string Outcome(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception)
        {
            return "THROWS:" + exception.GetType().FullName;
        }
    }

    /// <summary>同一 JSON、同一选项下两边读取结果必须一致：要么渲染结果相同，要么抛出同一类型的异常。</summary>
    private static void AssertSameRead<T>(string json, JsonSerializerOptions options, string label, Func<T?, string> render)
    {
        var direct = Outcome(() => render(JsonSerializer.Deserialize<T>(json, options)));
        var helper = Outcome(() => render(JsonHelper.Deserialize<T>(json, options)));
        Assert.True(direct == helper, label + "：反序列化结果不同\n直接调用: " + direct + "\nJsonHelper: " + helper);
    }

    public sealed class Sample
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public List<long>? Ids { get; set; }

        public DayOfWeek Day { get; set; }

        public DateTime? At { get; set; }

        public Nested? Inner { get; set; }
    }

    public sealed class Nested
    {
        public string? Note { get; set; }

        public decimal Amount { get; set; }
    }

    public sealed class WireShape
    {
        public int Code { get; set; }

        public string? Message { get; set; }

        public bool? Granted { get; set; }

        public long CommittedAt { get; set; }
    }

    public interface IShape
    {
        string Sku { get; }
    }

    public sealed class Shape : IShape
    {
        public string Sku { get; set; } = string.Empty;

        public string Extra { get; set; } = string.Empty;
    }

    [Fact]
    public void HistoricalStringArray_PreservesTypeOrderAndBytes()
    {
        var values = Assert.IsType<string[]>(Samples().Single(item => item.Name == "string[]").Value);
        Assert.Equal(PaymentConfigProtocolTests.HistoricalBytes(1), JsonHelper.SerializeToUtf8Bytes(values, JsonSerializerOptions.Default));
    }
}
