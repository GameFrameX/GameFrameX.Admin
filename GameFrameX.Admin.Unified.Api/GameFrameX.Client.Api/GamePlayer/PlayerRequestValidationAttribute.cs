using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace GameFrameX.Client.Api.GamePlayer;

/// <summary>
/// 角色接口的传输错误约定为空正文的 400 或 415。在 MVC 自动校验和错误信封之前处理，
/// 已绑定的业务参数仍由会话服务在身份校验后判断。
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class PlayerRequestValidationAttribute : ActionFilterAttribute
{
    public PlayerRequestValidationAttribute()
    {
        Order = int.MinValue;
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        // MVC 也支持 text/json，角色协议仅接受 application/json 及其 +json 变体。
        var request = context.HttpContext.Request;
        if (request.ContentType != null && !request.HasJsonContentType())
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            context.Result = new EmptyResult();
            return;
        }

        if (context.ModelState.IsValid)
        {
            return;
        }

        var unsupported = context.ModelState.Values.SelectMany(value => value.Errors)
            .Any(error => error.Exception is UnsupportedContentTypeException);
        context.HttpContext.Response.StatusCode = unsupported
            ? StatusCodes.Status415UnsupportedMediaType
            : StatusCodes.Status400BadRequest;
        context.Result = new EmptyResult();
    }
}
