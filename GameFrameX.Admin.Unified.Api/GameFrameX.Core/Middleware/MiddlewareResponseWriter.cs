using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Middleware;

/// <summary>在 MVC 之前写出与业务接口一致的 Foundation 信封。</summary>
public static class MiddlewareResponseWriter
{
    /// <summary>
    /// 写出 Foundation 统一信封（7 字段，camelCase，与 MVC action 线缆一致），HTTP 状态码由调用方给定。
    /// </summary>
    /// <typeparam name="T">信封 data 载荷类型。</typeparam>
    /// <param name="context">HTTP 上下文。</param>
    /// <param name="statusCode">HTTP 状态码。</param>
    /// <param name="result">已构造的信封。</param>
    public static async Task WriteEnvelopeAsync<T>(HttpContext context, int statusCode, HttpJsonResultData<T> result)
    {
        ClientRequestTrace.Current?.Step("写入中间件响应", $"HTTP={statusCode} code={result.Code}");
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonHelper.Serialize(result, Serialization.HostJsonContract.Envelope));
    }
}