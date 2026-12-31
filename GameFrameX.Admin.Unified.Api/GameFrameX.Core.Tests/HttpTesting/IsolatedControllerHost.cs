using Microsoft.AspNetCore.Routing;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.HttpTesting;

/// <summary>每个模拟宿主只发现指定的内部控制器，避免通配路由与其他测试或生产端点冲突。</summary>
internal sealed class IsolatedControllerHost<TController> : IApplicationFeatureProvider<ControllerFeature>
    where TController : ControllerBase
{
    public static WebApplication Build<THandler>(WebApplicationBuilder builder, THandler handler)
        where THandler : Delegate
    {
        builder.Services.AddSingleton(handler);
        builder.Services.AddControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.FeatureProviders.Add(new IsolatedControllerHost<TController>());
        });

        var application = builder.Build();
        application.MapControllers();
        var endpoints = ((IEndpointRouteBuilder)application).DataSources.SelectMany(source => source.Endpoints);
        var endpoint = Assert.Single(endpoints);
        Assert.Equal(typeof(TController), endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType());
        Assert.Equal("POST", Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods));
        return application;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        feature.Controllers.Add(typeof(TController).GetTypeInfo());
    }
}
