using GameFrameX.Core.Result;

namespace GameFrameX.Core.Filter;

/// <summary>将可信归属与本人认证的拒绝映射为稳定 HTTP 状态和信封，不泄露目标对象。</summary>
public sealed class ApplicationRuntimeRejectionFilter : IExceptionFilter
{
    /// <summary>只处理显式的归属拒绝，其他异常仍交给宿主既有错误处理。</summary>
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not BadHttpRequestException rejection || rejection.StatusCode is not (403 or 404)) { return; }
        var result = rejection.StatusCode == 404
            ? GameApiResult.Error<object>(CommonErrorCode.NotFound, "不存在")
            : GameApiResult.Error<object>(AuthErrorCode.Unauthorized, "未授权");
        context.Result = new ObjectResult(result) { StatusCode = rejection.StatusCode };
        context.ExceptionHandled = true;
    }
}
