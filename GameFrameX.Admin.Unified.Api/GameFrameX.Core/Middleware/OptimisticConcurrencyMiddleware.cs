using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Middleware;

/// <summary>
/// 将 SqlSugar 乐观锁冲突转换为三个 API Host 共用的 HTTP 409 响应。
/// </summary>
public sealed class OptimisticConcurrencyMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化乐观锁异常中间件。
    /// </summary>
    public OptimisticConcurrencyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 执行请求并将版本冲突规范化为 HTTP 409。
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (VersionExceptions)
        {
            await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status409Conflict,
                HttpJsonResultData<object>.Error((int)CommonErrorCode.ConcurrencyConflict, ErrorLocalizer.Localize(CommonErrorCode.ConcurrencyConflict)));
        }
    }
}
