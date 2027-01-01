using GameFrameX.Web.Api.Filter;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Filter;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Web.Api.DependencyInjection;

public static class AdminApiMvcBuilderExtensions
{
    public static IMvcBuilder AddAdminControllers(this IServiceCollection services)
    {
        services.AddSingleton<AdminInvalidModelStateFilter>();
        return services.AddHostControllers(options => options.Filters.AddService<AdminInvalidModelStateFilter>(), isAdmin: true)
            .ConfigureApiBehaviorOptions(options =>
            {
                // 保留管理端既有行为，仅绑定失败交给统一错误工厂，业务校验仍由服务处理。
                options.SuppressModelStateInvalidFilter = true;
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = context =>
                    ModelStateErrorResponseFactory.Create(context, includeFieldErrors: false);
            });
    }
}
