using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Filter;

/// <summary>将 MVC 异常转换为本地化错误响应。</summary>
public sealed class ResponseExceptionFilter : IAsyncExceptionFilter
{
    public Task OnExceptionAsync(ExceptionContext context)
    {
        var (statusCode, code) = context.Exception switch
        {
            VersionExceptions => (StatusCodes.Status409Conflict, (int)CommonErrorCode.ConcurrencyConflict),
            BusinessException business => (business.HttpStatusCode, business.Code),
            _ => (StatusCodes.Status500InternalServerError, (int)SystemErrorCode.InnerError)
        };
        if (context.Exception is not BusinessException and not VersionExceptions || context.Exception.InnerException != null)
        {
            context.HttpContext.RequestServices?.GetService<ILogger<ResponseExceptionFilter>>()?.LogError(context.Exception, "请求失败");
        }
        context.Result = new JsonResult(HttpJsonResultData<object>.Error(code, ErrorLocalizer.Localize(code)))
        {
            StatusCode = statusCode
        };
        context.ExceptionHandled = true;
        return Task.CompletedTask;
    }
}
