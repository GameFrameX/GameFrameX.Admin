namespace GameFrameX.Core.Middleware;

/// <summary>处理 MVC 过滤器之外的异常，不覆盖已经开始发送的响应。</summary>
public sealed class UnhandledExceptionMiddleware
{
    private readonly RequestDelegate _next;

    public UnhandledExceptionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception) when (ExceptionResponseFactory.CanHandle(context, exception))
        {
            context.Response.Clear();
            var (statusCode, result) = ExceptionResponseFactory.Create(context, exception);
            await MiddlewareResponseWriter.WriteEnvelopeAsync(context, statusCode, result);
        }
    }
}
