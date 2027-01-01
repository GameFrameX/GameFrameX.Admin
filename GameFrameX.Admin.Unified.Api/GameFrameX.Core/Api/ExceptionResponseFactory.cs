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
        var (statusCode, result) = exception switch
        {
            VersionExceptions => (StatusCodes.Status409Conflict, CreateError(CommonErrorCode.ConcurrencyConflict)),
            BusinessException business => (business.HttpStatusCode, HttpJsonResultData<object>.Error(business.Code, ErrorLocalizer.Localize(business.Code))),
            BadHttpRequestException { StatusCode: 403 } => (StatusCodes.Status403Forbidden, CreateError(AuthErrorCode.Unauthorized)),
            BadHttpRequestException { StatusCode: 404 } => (StatusCodes.Status404NotFound, CreateError(CommonErrorCode.NotFound)),
            BadHttpRequestException rejection => (rejection.StatusCode, CreateError(CommonErrorCode.ParameterValidationFailed)),
            _ => (StatusCodes.Status500InternalServerError, CreateError(SystemErrorCode.InnerError))
        };
        if (statusCode >= 500 || exception.InnerException != null)
        {
            context.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(typeof(ExceptionResponseFactory).FullName!)
                .LogError(exception, "请求失败 {Method} {Path}", context.Request.Method, context.Request.Path);
        }

        return (statusCode, result);
    }

    private static HttpJsonResultData<object> CreateError<TErrorCode>(TErrorCode code) where TErrorCode : struct, System.Enum
    {
        return HttpJsonResultData<object>.Error(code, ErrorLocalizer.Localize(code));
    }
}
