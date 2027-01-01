using GameFrameX.Core.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace GameFrameX.Core.Bootstrap;

/// <summary>
/// 三个宿主共享基础文档配置，各自追加专属过滤器。
/// </summary>
public static class HostBootstrapSwaggerExtensions
{
    /// <summary>
    /// 判定 host 是否暴露 Swagger：开发环境默认开启；生产/Docker 通过配置 <c>Swagger:Enabled</c>
    /// （环境变量 Swagger__Enabled）显式开启，兼顾「容器内可访问」与「生产默认不外泄文档」。
    /// </summary>
    /// <param name="environment">host 环境。</param>
    /// <param name="configuration">host 配置。</param>
    public static bool IsHostSwaggerEnabled(this IWebHostEnvironment environment, IConfiguration configuration)
    {
        return environment.IsDevelopment() || configuration.GetValue("Swagger:Enabled", false);
    }

    /// <summary>
    /// 注册 Swagger 生成器：文档标题取入口程序集名，递归收录 XML 注释，按相对路径排序 action。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">宿主专属的文档过滤器配置。</param>
    public static IServiceCollection AddHostSwaggerGen(this IServiceCollection services, Action<SwaggerGenOptions>? configure = null)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(swaggerGenOptions =>
        {
            const string version = "v1";
            swaggerGenOptions.SchemaFilter<ResponseEnvelopeSchemaFilter>();
            swaggerGenOptions.OperationFilter<ResponseEnvelopeOperationFilter>();
            swaggerGenOptions.SwaggerDoc(version, new OpenApiInfo
            {
                Title = Assembly.GetEntryAssembly()?.GetName().Name ?? "GameFrameX",
                Version = version
            });

            var directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
            var fileList = directoryInfo.GetFiles("*.xml", SearchOption.AllDirectories);
            foreach (var fileInfo in fileList)
            {
                swaggerGenOptions.IncludeXmlComments(fileInfo.FullName, true);
            }

            swaggerGenOptions.OrderActionsBy(s => s.RelativePath);
            configure?.Invoke(swaggerGenOptions);
        });
        return services;
    }

    /// <summary>
    /// 暴露 Swagger 文档与 UI；仅在 <see cref="IsHostSwaggerEnabled"/> 为真时调用。
    /// </summary>
    /// <param name="app">host 应用。</param>
    public static void UseHostSwaggerUi(this IApplicationBuilder app)
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
}