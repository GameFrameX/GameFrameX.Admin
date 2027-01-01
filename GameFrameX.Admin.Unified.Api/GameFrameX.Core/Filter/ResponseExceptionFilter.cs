namespace GameFrameX.Core.Filter;

/// <summary>专属异常过滤器优先处理，其余 MVC 异常统一返回本地化错误。</summary>
public sealed class ResponseExceptionFilter : IAsyncExceptionFilter, ITransientDependency
{
    public Task OnExceptionAsync(ExceptionContext context)
    {
        if (context.ExceptionHandled || !ExceptionResponseFactory.CanHandle(context.HttpContext, context.Exception))
        {
            return Task.CompletedTask;
        }

        var (statusCode, result) = ExceptionResponseFactory.Create(context.HttpContext, context.Exception);
        context.Result = new JsonResult(result) { StatusCode = statusCode };
        context.ExceptionHandled = true;
        return Task.CompletedTask;
    }
}
