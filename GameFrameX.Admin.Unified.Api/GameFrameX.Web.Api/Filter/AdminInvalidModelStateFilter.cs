using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace GameFrameX.Web.Api.Filter;

/// <summary>管理端绑定失败返回统一的 400 信封，保留既有业务校验语义。</summary>
public sealed class AdminInvalidModelStateFilter : IActionFilter
{
    private readonly ApiBehaviorOptions _options;

    public AdminInvalidModelStateFilter(IOptions<ApiBehaviorOptions> options)
    {
        _options = options.Value;
    }

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!HasBindingFailure(context))
        {
            return;
        }

        // 孤立宿主/测试未配置工厂时保持既有放行行为，不在防线自身引入 NRE
        if (_options.InvalidModelStateResponseFactory == null)
        {
            return;
        }

        context.Result = _options.InvalidModelStateResponseFactory(context);
    }

    /// <summary>
    /// 绑定失败的判据：错误携带 Exception（TryAddModelException）或 ErrorMessage 为空——
    /// 校验特性违规走 TryAddModelError，ErrorMessage 恒非空且无 Exception，二者以此区分。
    /// </summary>
    private static bool HasBindingFailure(ActionExecutingContext context)
    {
        foreach (var entry in context.ModelState.Values)
        {
            foreach (var error in entry.Errors)
            {
                if (error.Exception != null || string.IsNullOrEmpty(error.ErrorMessage))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}