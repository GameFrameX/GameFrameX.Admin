using GameFrameX.Core.Serialization;
using System.Text.Json;
using GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess;
using GameFrameX.Foundation.Json;
using GameFrameX.Email.TencentSes;

namespace GameFrameX.Core.Tests.JsonMigration;

/// <summary>
/// C422 返修：绕开所有上游守卫，直接调用真实的公开入口，固定它们在 null、空串、纯空白、"null" 字面量、正常输入与
/// 非法 JSON 下的异常类型、异常消息和返回值或输出字节。期望值抄录自 ac6233a6 的原始实现（System.Text.Json 直接调用），
/// 与独立复验在真实方法上测得的结果一致：SES Parse 对空串和纯空白抛 JsonException、对 null 抛 ArgumentNullException、
/// 对 "null" 返回 null。SES 使用 JsonHelper 的 UTF-8 重载保留空白输入的 JsonException，
/// NormalizeScopesJson 对空引用显式写入 JSON null。原生序列化仅用于独立对照。
/// </summary>
public sealed class JsonHelperMigrationPublicEntryBoundaryTests
{
    private const string ValidTemplateJson = "{\"username\":\"玩家\",\"verification_code\":\"654321\",\"expiry_minutes\":\"10\"}";

    private static readonly string?[] BoundaryInputs =
    {
        null, string.Empty, "  ", "\t\r\n", "null", "{", "{}", "{\"username\":\"x\"}", "{\"roleId\":1}", ValidTemplateJson,
    };

    [Fact]
    public void SendEmailTemplateDataParse_Null_ThrowsArgumentNullException()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => SendEmailTemplateData.Parse(null!));
        Assert.Equal("json", exception.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\t\r\n")]
    public void SendEmailTemplateDataParse_EmptyOrWhitespace_ThrowsJsonException(string json)
    {
        Assert.Throws<JsonException>(() => SendEmailTemplateData.Parse(json));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("not-json")]
    [InlineData("[]")]
    public void SendEmailTemplateDataParse_InvalidJson_ThrowsJsonException(string json)
    {
        Assert.Throws<JsonException>(() => SendEmailTemplateData.Parse(json));
    }

    [Fact]
    public void SendEmailTemplateDataParse_NullLiteralAndNormalInput_ReturnOriginalResults()
    {
        Assert.Null(SendEmailTemplateData.Parse("null"));
        var parsed = SendEmailTemplateData.Parse(ValidTemplateJson)!;
        Assert.Equal("玩家", parsed.Username);
        Assert.Equal("654321", parsed.VerificationCode);
        Assert.Equal("10", parsed.ExpiryMinutes);
        var upperKeys = SendEmailTemplateData.Parse("{\"Username\":\"u\",\"VERIFICATION_CODE\":\"1\"}");
        Assert.Null(upperKeys!.Username);
    }

    [Fact]
    public void SendEmailTemplateDataParse_MatchesOriginalDirectCallForEveryBoundaryInput()
    {
        var wireOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        foreach (var json in BoundaryInputs)
        {
            var expected = Outcome(() => Render(JsonSerializer.Deserialize<SendEmailTemplateData>(json!, wireOptions)));
            var actual = Outcome(() => Render(SendEmailTemplateData.Parse(json!)));
            Assert.True(string.Equals(expected, actual, StringComparison.Ordinal), "输入 " + Show(json) + "\n原始直接调用: " + expected + "\n当前实现: " + actual);
        }
    }

    [Fact]
    public void NormalizeScopesJson_Null_WritesJsonNullLiteral()
    {
        Assert.Equal("null", GameAppOpenAccessService.NormalizeScopesJson(null!));
    }

    [Fact]
    public void NormalizeScopesJson_NormalInput_ReturnsOriginalText()
    {
        Assert.Equal("[\"package-report\",\"\\u8303\\u56F4 \\u003Cb\\u003E\\u0026\\u0022\"]", GameAppOpenAccessService.NormalizeScopesJson(new List<string> { "package-report", "范围 <b>&\"" }));
        Assert.Equal("[]", GameAppOpenAccessService.NormalizeScopesJson(new List<string>()));
    }

    /// <summary>字符串重载会提前拒绝空白输入，公开入口必须保留原来的异常和空值约定。</summary>
    [Fact]
    public void PublicEntries_PreserveWhitespaceAndNullSemantics()
    {
        var templateOptions = JsonSerializerOptionsProvider.PlainSnakeCaseLower;
        foreach (var input in new[] { string.Empty, "  ", "\t\r\n" })
        {
            Assert.Throws<ArgumentException>(() => JsonHelper.Deserialize<SendEmailTemplateData>(input, templateOptions));
            Assert.Throws<JsonException>(() => SendEmailTemplateData.Parse(input));
        }

        Assert.Throws<ArgumentNullException>(() => JsonHelper.Serialize((object)null!, JsonSerializerOptions.Default));
        Assert.Equal("null", GameAppOpenAccessService.NormalizeScopesJson(null!));
    }

    private static string? Render(SendEmailTemplateData? data)
    {
        return data is null ? null : data.Username + "|" + data.VerificationCode + "|" + data.ExpiryMinutes;
    }

    /// <summary>把一次调用折叠成可比对的文本：返回 null、返回值渲染结果，或异常类型加完整消息。</summary>
    private static string Outcome(Func<string?> action)
    {
        try
        {
            var value = action();
            return value is null ? "<返回 null>" : "返回 " + value;
        }
        catch (Exception exception)
        {
            return "抛出 " + exception.GetType().FullName + ": " + exception.Message;
        }
    }

    private static string Show(string? json)
    {
        return json is null ? "null" : "\"" + json.Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
    }
}
