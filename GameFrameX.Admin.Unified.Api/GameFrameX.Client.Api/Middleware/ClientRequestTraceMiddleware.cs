using GameFrameX.Core.Logging;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace GameFrameX.Client.Api.Middleware;

/// <summary>在回调解析和验签前建立请求追踪，覆盖短路响应。只使用 MVC 元数据，不记录实际地址。</summary>
public sealed class ClientRequestTraceMiddleware
{
    private readonly RequestDelegate next;

    public ClientRequestTraceMiddleware(RequestDelegate next)
    {
        this.next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action == null)
        {
            await next(context);
            return;
        }

        using (var trace = new ClientRequestTrace(context.TraceIdentifier, $"{action.ControllerName}.{action.ActionName}"))
        {
            trace.Step("解析回调路由", $"方法={context.Request.Method}");
            try
            {
                await next(context);
                trace.Write($"响应 HTTP={context.Response.StatusCode} 客户端已取消={context.RequestAborted.IsCancellationRequested}");
            }
            catch (Exception exception)
            {
                trace.Failure(exception);
                throw;
            }
        }
    }
}
