using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Filter;

/// <summary>
/// Admin 统一响应 MVC 过滤器。
/// </summary>
public sealed class AdminResultFilter : IAsyncActionFilter, IAsyncExceptionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception != null || executed.ExceptionHandled || ShouldSkip(context))
        {
            return;
        }

        if (executed.Result is ObjectResult objectResult)
        {
            // action 已显式返回统一信封（HttpJsonResultData&lt;Output&gt）时直接透传，防止双重包装
            if (objectResult.Value is IHttpJsonResult)
            {
                return;
            }

            objectResult.Value = HttpJsonResultData<object>.Success(objectResult.Value!);
            objectResult.DeclaredType = typeof(HttpJsonResultData<object>);
            objectResult.StatusCode ??= StatusCodes.Status200OK;
            return;
        }

        if (executed.Result is EmptyResult)
        {
            executed.Result = new JsonResult(HttpJsonResultData<object>.Success())
            {
                StatusCode = StatusCodes.Status200OK,
            };
        }
    }

    public Task OnExceptionAsync(ExceptionContext context)
    {
        var (statusCode, code) = context.Exception switch
        {
            VersionExceptions => (StatusCodes.Status409Conflict, (int)CommonErrorCode.ConcurrencyConflict),
            BusinessException business => (business.HttpStatusCode, business.Code),
            _ => (StatusCodes.Status500InternalServerError, (int)SystemErrorCode.InnerError),
        };
        if (context.Exception is not BusinessException and not VersionExceptions || context.Exception.InnerException != null)
        {
            context.HttpContext.RequestServices?.GetService<ILogger<AdminResultFilter>>()?.LogError(context.Exception, "管理端请求失败");
        }
        context.Result = new JsonResult(HttpJsonResultData<object>.Error(code, ErrorLocalizer.Localize(code)))
        {
            StatusCode = statusCode,
        };
        context.ExceptionHandled = true;
        return Task.CompletedTask;
    }

    private static bool ShouldSkip(FilterContext context)
    {
        return context.ActionDescriptor.EndpointMetadata.OfType<NonUnifyAttribute>().Any()
               || context.Filters.OfType<NonUnifyAttribute>().Any()
               || context.ActionDescriptor.EndpointMetadata.OfType<NonActionAttribute>().Any();
    }
}
