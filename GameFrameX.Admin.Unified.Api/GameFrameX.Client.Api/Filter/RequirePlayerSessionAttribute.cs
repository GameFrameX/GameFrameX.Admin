using GameFrameX.Client.Api.Services.Auth;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GameFrameX.Client.Api.Filter;

/// <summary>默认验证同一应用的玩家会话。正文中的账号标识只能用于一致性检查。</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class RequirePlayerSessionAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var applicationId = await httpContext.RequestServices.GetRequiredService<ApplicationRuntimeResolver>()
            .RequireAsync(httpContext);
        if (!context.ActionDescriptor.EndpointMetadata.OfType<RequireApplicationOnlyAttribute>().Any())
        {
            var request = context.ActionArguments.Values.OfType<IPlayerIdentityRequest>().SingleOrDefault();
            var accessToken = (request as IPlayerAccessTokenRequest)?.AccessToken;
            if (request is IPlayerAccessTokenRequest && string.IsNullOrWhiteSpace(accessToken))
            {
                throw new BadHttpRequestException("缺少玩家身份凭证", StatusCodes.Status403Forbidden);
            }

            var identity = await PlayerSession.RequireIdentityAsync(httpContext, applicationId, request?.UserId, accessToken);
            httpContext.Features.Set(new PlayerSession(applicationId, identity.UserId));
        }

        await next();
    }
}