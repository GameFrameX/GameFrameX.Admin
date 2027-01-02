using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.Middleware;

/// <summary>
/// 公开 provider 回调路由解析中间件。
/// <para>该中间件只处理白名单回调入口；provider 签名或 JWT 仍由具体回调 action 使用主库配置校验。</para>
/// </summary>
public sealed class PublicCallbackResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public PublicCallbackResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, PublicCallbackRouteResolver routeResolver)
    {
        if (!routeResolver.IsPublicCallback(context))
        {
            await _next(context);
            return;
        }

        var result = routeResolver.Resolve(context);
        if (!result.IsSuccess)
        {
            await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status404NotFound,
                HttpJsonResultData<object>.Error(CommonErrorCode.NotFound, ErrorLocalizer.Localize(CommonErrorCode.NotFound)));
            return;
        }

        var routeContext = result.Context;
        if (routeContext == null)
        {
            await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status400BadRequest,
                HttpJsonResultData<object>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed)));
            return;
        }

        ClientRequestTrace.Current?.Write($"回调分包 PackageId={routeContext.PackageId}");
        context.Items[PublicCallbackRouteContext.ItemKey] = routeContext;
        if (routeContext.PackageId.HasValue)
        {
            context.Items[PaymentOptionSettingProvider.PackageIdKey] = routeContext.PackageId.Value;
        }

        await _next(context);
    }
}