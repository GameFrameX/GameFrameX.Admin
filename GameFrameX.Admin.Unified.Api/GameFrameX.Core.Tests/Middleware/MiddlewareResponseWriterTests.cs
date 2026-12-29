using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Result;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using GameFrameX.Core.Middleware;

namespace GameFrameX.Core.Tests.Middleware;

/// <summary>
/// C270 共享中间件错误响应 writer 行为测试：两种 wire 形态（PascalCase 通用错误 / camelCase 信封码）。
/// </summary>
public sealed class MiddlewareResponseWriterTests
{
    [Fact]
    public async Task WriteRejectedAsync_PascalCaseShape_CodeEqualsStatusCode()
    {
        var context = CreateContext();

        await MiddlewareResponseWriter.WriteRejectedAsync(context, StatusCodes.Status401Unauthorized, "无效的签名头");

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal("application/json", context.Response.ContentType);
        using (var document = await ParseBodyAsync(context))
        {
            Assert.Equal(StatusCodes.Status401Unauthorized, document.RootElement.GetProperty("Code").GetInt32());
            Assert.Equal("无效的签名头", document.RootElement.GetProperty("Message").GetString());
            Assert.False(document.RootElement.TryGetProperty("code", out _));
        }
    }

    [Fact]
    public async Task WriteEnvelopeRejectedAsync_CamelCaseEnvelopeShape()
    {
        var context = CreateContext();

        await MiddlewareResponseWriter.WriteEnvelopeRejectedAsync(context, StatusCodes.Status400BadRequest, 60106, "信封解密失败");

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/json", context.Response.ContentType);
        using (var document = await ParseBodyAsync(context))
        {
            // 与 MVC 主信封同一 Foundation 形态：8 字段齐全、camelCase，data 为 null。
            Assert.Equal(new[] { "code", "data", "errorCode", "extras", "message", "time", "trackId", "type" },
                document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(60106, document.RootElement.GetProperty("code").GetInt32());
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
            GameApiResult.Error<object>(CommonErrorCode.ConcurrencyConflict, "冲突"));

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        using (var document = await ParseBodyAsync(context))
        {
            Assert.Equal((int)CommonErrorCode.ConcurrencyConflict, document.RootElement.GetProperty("code").GetInt32());
            Assert.Equal("冲突", document.RootElement.GetProperty("message").GetString());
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