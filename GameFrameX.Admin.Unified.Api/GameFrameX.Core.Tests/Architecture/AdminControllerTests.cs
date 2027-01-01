using System.Reflection;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Base;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class AdminControllerTests
{
    [Fact]
    public void SharedCrudActionsUseTheirDeclaredService()
    {
        var controllers = AdminEndpointGoldenSnapshotTests.Actions.Value
            .Select(action => action.ControllerTypeInfo.AsType()).Distinct().ToArray();
        var services = typeof(GameMailTemplateCategoryService).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && IsCrudService(type)).ToArray();
        Assert.NotEmpty(services);
        foreach (var service in services)
        {
            var controller = typeof(AdminController<>).MakeGenericType(service);
            Assert.Contains(controllers, controller.IsAssignableFrom);
        }

        foreach (var controller in controllers)
        {
            // 允许注入日志等辅助依赖，禁止另存共享 CRUD 服务绕过主服务字段。
            var fields = controller.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            Assert.DoesNotContain(fields, field => IsCrudService(field.FieldType));
        }
    }

    private static bool IsCrudService(Type? type)
    {
        while (type != null)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(BaseService<>))
            {
                return true;
            }

            type = type.BaseType;
        }

        return false;
    }

    [Fact]
    public void ExtraDependenciesAreAllowedButForeignActionsAreForbidden()
    {
        var service = new ProbeService();
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = typeof(ProbeController).GetTypeInfo(),
            ActionName = "Page",
            AttributeRouteInfo = new AttributeRouteInfo { Template = "api/Probe/Page" }
        };
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(descriptor), null));
        Assert.Same(descriptor, service.Require(context, "page"));
        Assert.Equal(403, Assert.Throws<BusinessException>(() => service.Require(context, "export")).HttpStatusCode);
        var other = Application.ReadServiceTestAuthorization.ResolveAction("api/GameMailTemplateCategory/Page");
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(other), null));
        Assert.Equal(403, Assert.Throws<BusinessException>(() => service.Require(context, "page")).HttpStatusCode);
        Assert.Equal(403, Assert.Throws<BusinessException>(() => service.Require(new DefaultHttpContext(), "page")).HttpStatusCode);
    }

    private sealed class ProbeService : BaseService<GameMailTemplateCategoryEntity>
    {
        public ProbeService() : base(null!)
        {
        }

        public ControllerActionDescriptor Require(HttpContext context, string action)
        {
            return RequireControllerAction(context, action);
        }
    }

    [NonController]
    private sealed class ProbeController : AdminController<ProbeService>
    {
        public ProbeController(ProbeService service, IHttpContextAccessor accessor) : base(service)
        {
            ArgumentNullException.ThrowIfNull(accessor);
        }
    }
}
