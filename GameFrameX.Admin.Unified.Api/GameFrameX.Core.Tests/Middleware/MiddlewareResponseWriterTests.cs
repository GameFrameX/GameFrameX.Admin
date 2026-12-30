using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Core.Enum.Errors;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using GameFrameX.Core.Middleware;

namespace GameFrameX.Core.Tests.Middleware;

/// <summary>
/// C270 共享中间件错误响应 writer 行为测试：拒绝响应统一使用 Foundation 信封。
/// </summary>
public sealed class MiddlewareResponseWriterTests
{
    [Fact]
    public async Task WriteEnvelopeAsync_TransportErrorCodeUsesFoundationEnvelope()
    {
        var context = CreateContext();

        await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status400BadRequest,
                HttpJsonResultData<object>.Error((int)TransportErrorCode.DecryptionFailed, ErrorLocalizer.Localize(TransportErrorCode.DecryptionFailed)));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/json", context.Response.ContentType);
        using (var document = await ParseBodyAsync(context))
        {
            // 与 MVC 主信封同一 Foundation 形态：8 字段齐全、camelCase，data 为 null。
            Assert.Equal(new[] { "code", "data", "errorCode", "extras", "message", "time", "trackId", "type" },
                document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(20300006, document.RootElement.GetProperty("code").GetInt32());
            Assert.Equal("信封解密失败", document.RootElement.GetProperty("message").GetString());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("data").ValueKind);
            Assert.Equal(JsonValueKind.Number, document.RootElement.GetProperty("time").ValueKind);
            Assert.False(document.RootElement.TryGetProperty("Code", out _));
        }
    }

    [Fact]
    public async Task WriteEnvelopeAsync_PreservesDataAndStatusCode()
    {
        var context = CreateContext();

        await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status409Conflict,
            HttpJsonResultData<object>.Error((int)CommonErrorCode.ConcurrencyConflict, ErrorLocalizer.Localize(CommonErrorCode.ConcurrencyConflict)));

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        using (var document = await ParseBodyAsync(context))
        {
            Assert.Equal((int)CommonErrorCode.ConcurrencyConflict, document.RootElement.GetProperty("code").GetInt32());
            Assert.Equal(ErrorLocalizer.Localize(CommonErrorCode.ConcurrencyConflict), document.RootElement.GetProperty("message").GetString());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("data").ValueKind);
        }
    }

    private static DefaultHttpContext CreateContext()
    {
        return new DefaultHttpContext
        {
            Response =
            {
                Body = new MemoryStream(),
            },
        };
    }

    private static async Task<JsonDocument> ParseBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonDocument.ParseAsync(context.Response.Body);
    }
}