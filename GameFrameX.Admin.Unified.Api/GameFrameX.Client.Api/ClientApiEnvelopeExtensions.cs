using GameFrameX.Core.Filter;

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
                ModelStateErrorResponseFactory.Create(context, includeFieldErrors: true);
        });
        return services;
    }
}
