using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Api;

/// <summary>MVC 和中间件共用错误映射，异常详情仅写入日志。</summary>
public static class ExceptionResponseFactory
{
    public static bool CanHandle(HttpContext context, Exception exception)
    {
        return !context.Response.HasStarted &&
               !(context.RequestAborted.IsCancellationRequested && exception is OperationCanceledException or IOException);
    }

    public static (int StatusCode, HttpJsonResultData<object> Result) Create(HttpContext context, Exception exception)
    {
        var (statusCode, code) = exception switch
        {
            VersionExceptions => (StatusCodes.Status409Conflict, (int)CommonErrorCode.ConcurrencyConflict),
            BusinessException business => (business.HttpStatusCode, business.Code),
            BadHttpRequestException { StatusCode: 403 } => (StatusCodes.Status403Forbidden, (int)AuthErrorCode.Unauthorized),
            BadHttpRequestException { StatusCode: 404 } => (StatusCodes.Status404NotFound, (int)CommonErrorCode.NotFound),
            BadHttpRequestException rejection => (rejection.StatusCode, (int)CommonErrorCode.ParameterValidationFailed),
            _ => (StatusCodes.Status500InternalServerError, (int)SystemErrorCode.InnerError)
        };
        if (statusCode >= 500 || exception.InnerException != null)
        {
            context.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(typeof(ExceptionResponseFactory).FullName!)
                .LogError(exception, "请求失败 {Method} {Path}", context.Request.Method, context.Request.Path);
        }

        return (statusCode, HttpJsonResultData<object>.Error(code, ErrorLocalizer.Localize(code)));
    }
}
