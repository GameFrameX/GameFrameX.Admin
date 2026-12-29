using GameFrameX.Core.Localization.Errors;
using Microsoft.AspNetCore.Diagnostics;

namespace GameFrameX.Client.Api;

/// <summary>
/// Client.Api 非业务路径的信封收口：模型校验 400 与未处理异常 500 都与业务接口写同一个 Foundation 统一信封，
/// 客户端在任何响应上都能按 code / message 处理。
/// </summary>
public static class ClientApiEnvelopeExtensions
{
    /// <summary>
    /// [ApiController] 模型校验失败改为 400 + 信封（code = ParameterValidationFailed，extras 带各字段错误），
    /// 不再返回 ASP.NET 默认的 ProblemDetails。
    /// </summary>
    public static IServiceCollection AddClientApiEnvelopeResponses(this IServiceCollection services)
    {
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
            {
                var errors = context.ModelState
                    .Where(item => item.Value?.Errors.Count > 0)
                    .ToDictionary(item => item.Key, item => item.Value!.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? error.Exception?.Message : error.ErrorMessage).ToArray());
                var result = GameApiResult.Error<object>(CommonErrorCode.ParameterValidationFailed,
                    ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                result.Extras = errors;
                return new ObjectResult(result) { StatusCode = StatusCodes.Status400BadRequest };
            };
        });
        return services;
    }

    /// <summary>
    /// 未处理异常统一为 500 + 信封（code = InnerError）。仅 Development 环境在 message 末尾附堆栈，其它环境不回传异常原文；
    /// 须挂在请求本地化之后，使 message 按请求语言本地化。
    /// </summary>
    public static IApplicationBuilder UseClientApiEnvelopeExceptionHandler(this IApplicationBuilder application)
    {
        application.UseExceptionHandler(errorApplication =>
        {
            errorApplication.Run(async context =>
            {
                var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
                var services = context.RequestServices;
                services.GetService<ILoggerFactory>()?.CreateLogger(typeof(ClientApiEnvelopeExtensions).FullName!)
                    .LogError(error, "Client.Api 未处理异常 {Method} {Path}", context.Request.Method, context.Request.Path);
                var result = GameApiResult.Error<object>(SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
                if (error != null && services.GetRequiredService<IHostEnvironment>().IsDevelopment())
                {
                    var stack = error.StackTrace ?? "<no stack>";
                    if (stack.Length > 4000) { stack = stack[..4000] + "..."; }
                    result.Message += "\n[STACK]\n" + stack;
                }
                await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status500InternalServerError, result);
            });
        });
        return application;
    }
}
