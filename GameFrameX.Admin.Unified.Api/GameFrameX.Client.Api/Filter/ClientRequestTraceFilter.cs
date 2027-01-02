using GameFrameX.Core.Logging;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GameFrameX.Client.Api.Filter;

/// <summary>只读响应信封的业务码，不序列化操作参数或返回对象。</summary>
public sealed class ClientRequestTraceFilter : IAsyncResourceFilter, IAsyncActionFilter, IAsyncAlwaysRunResultFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ClientRequestTrace.Current?.Step("绑定请求参数");
        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ClientRequestTrace.Current?.Step("执行业务", $"参数有效={context.ModelState.IsValid}");
        await next();
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var envelope = (context.Result as ObjectResult)?.Value as IHttpJsonResult;
        ClientRequestTrace.Current?.Step("写入响应", envelope == null ? string.Empty : $"code={envelope.Code}");
        await next();
        ClientRequestTrace.Current?.Step("完成响应处理");
    }
}
