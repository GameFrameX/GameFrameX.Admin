using Microsoft.AspNetCore.Mvc.ApplicationParts;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Core.Bootstrap;

/// <summary>三个宿主共用 MVC 入口，保留管理端与游戏端的控制器范围和序列化契约。</summary>
public static class HostBootstrapMvcExtensions
{
    public static IMvcBuilder AddHostControllers(this IServiceCollection services,
        Action<MvcOptions>? configureControllers = null, bool isAdmin = false)
    {
        var builder = services.AddControllers(options =>
        {
            // MVC 异常过滤器逆序执行，登录阻断等专属处理优先。
            options.Filters.Add<ResponseExceptionFilter>();
            options.Filters.Add<ResponseEnvelopeFilter>();
            if (!isAdmin)
            {
                options.Filters.Add<GlobalRequestHandlerFilter>();
                options.Filters.Add<GlobalResponseHandlerFilter>();
                // 存量游戏客户端可能发送空字符串，继续由动作处理。
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            }

            configureControllers?.Invoke(options);
        }).ConfigureApiBehaviorOptions(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
                ModelStateErrorResponseFactory.Create(context, includeFieldErrors: !isAdmin);
        });

        if (isAdmin)
        {
            return builder.AddJsonOptions(options =>
            {
                // 保留 JSON 解析异常，避免 MVC 将其转换成与业务校验相同的纯文本错误。
                options.AllowInputFormatterExceptionMessages = false;
                JsonSerializerOptionsProvider.Configure(options.JsonSerializerOptions);
            });
        }

        return builder
            .ConfigureApplicationPartManager(manager =>
            {
                // Client 和 Hub 引用业务程序集，但只发布各自的控制器。
                foreach (var part in manager.ApplicationParts.OfType<AssemblyPart>()
                             .Where(part => part.Name is "GameFrameX.Core" or "GameFrameX.Application").ToArray())
                {
                    manager.ApplicationParts.Remove(part);
                }
            })
            .AddJsonOptions(config => JsonSerializerOptionsProvider.ConfigureGame(config.JsonSerializerOptions));
    }
}