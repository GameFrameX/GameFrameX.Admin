using GameFrameX.Core.Api;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Web.Api.ApiRouting;

public static class AdminApiMvcBuilderExtensions
{
    public static IMvcBuilder AddAdminControllers(this IServiceCollection services)
    {
        services.AddSingleton<AdminInvalidModelStateFilter>();
        return services.AddControllers(options =>
            {
                options.Conventions.Add(new RouteTokenTransformerConvention(new AdminRouteTokenTransformer()));
                options.Filters.AddService<AdminInvalidModelStateFilter>();
            })
            .ConfigureApiBehaviorOptions(options =>
            {
                // 保留管理端既有行为，仅绑定失败交给统一错误工厂，业务校验仍由服务处理。
                options.SuppressModelStateInvalidFilter = true;
                options.SuppressMapClientErrors = true;
            });
    }
}
