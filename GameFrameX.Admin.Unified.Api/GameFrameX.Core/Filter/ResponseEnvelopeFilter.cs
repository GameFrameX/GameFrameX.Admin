using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Filter;

/// <summary>将普通 MVC 成功结果包装为统一响应，保留已包装的结果。</summary>
public sealed class ResponseEnvelopeFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception != null || executed.ExceptionHandled ||
            ResponseEnvelopePolicy.ShouldSkip(context.ActionDescriptor.EndpointMetadata) ||
            ResponseEnvelopePolicy.ShouldSkip(context.Filters))
        {
            return;
        }

        if (executed.Result is ObjectResult objectResult)
        {
            // action 已显式返回统一信封（HttpJsonResultData&lt;Output&gt）时直接透传，防止双重包装
            if (ResponseEnvelopePolicy.IsEnvelope(objectResult.Value?.GetType()))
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
                StatusCode = StatusCodes.Status200OK
            };
        }
    }
}
