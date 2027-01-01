using System.Reflection;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory;
using GameFrameX.Application.PlayerCenter.GamePlayer;
using GameFrameX.Core.Api;
using GameFrameX.Core.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class AdminServiceBindingTests
{
    [Fact]
    public void AdminActionsHaveUnambiguousServiceBindings()
    {
        foreach (var action in AdminEndpointGoldenSnapshotTests.Actions.Value)
        {
            var serviceType = AdminServiceBinding.ServiceType(action);
            Assert.True(serviceType.IsClass && !serviceType.IsAbstract, action.DisplayName);
        }
    }

    [Fact]
    public void SameActionOnDifferentServiceAndWrongActionAreRejected()
    {
        var action = Application.ReadServiceTestAuthorization.ResolveAction("api/GameMailTemplateCategory/Page");
        var context = ContextFor(action);
        Assert.Same(action, AdminServiceBinding.RequireAction(context, typeof(GameMailTemplateCategoryService), "page"));
        AssertForbidden(context, typeof(GamePlayerService), "page");
        AssertForbidden(context, typeof(GameMailTemplateCategoryService), "export");
    }

    [Fact]
    public void MissingAndAmbiguousBindingsAreRejected()
    {
        AssertForbidden(null, typeof(GamePlayerService), "page");
        AssertForbidden(new DefaultHttpContext(), typeof(GamePlayerService), "page");
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = typeof(AmbiguousDependencies).GetTypeInfo(),
            ActionName = "Page",
            AttributeRouteInfo = new AttributeRouteInfo { Template = "api/GamePlayer/Page" }
        };
        AssertForbidden(ContextFor(descriptor), typeof(GamePlayerService), "page");
    }

    private static DefaultHttpContext ContextFor(ControllerActionDescriptor descriptor)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(descriptor), descriptor.DisplayName));
        return context;
    }

    private static void AssertForbidden(HttpContext? context, Type serviceType, string action)
    {
        var exception = Assert.Throws<BusinessException>(() => AdminServiceBinding.RequireAction(context, serviceType, action));
        Assert.Equal(403, exception.HttpStatusCode);
    }

    private sealed class AmbiguousDependencies
    {
        public AmbiguousDependencies(GamePlayerService playerService, GameMailTemplateCategoryService categoryService)
        {
        }
    }
}
