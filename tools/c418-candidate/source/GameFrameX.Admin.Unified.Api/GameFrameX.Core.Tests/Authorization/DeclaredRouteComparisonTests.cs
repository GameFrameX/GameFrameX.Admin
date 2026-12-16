using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace GameFrameX.Core.Tests.Authorization;

public class DeclaredRouteComparisonTests
{
    [ApplicationReadAction]
    public void Sample() { }

    [Theory]
    [InlineData("api/sample/read", true)]
    [InlineData("/api/sample/read/", false)]
    public void DeclaredReadComparesCatalogSpelling(string storedRoute, bool expected)
    {
        var accessor = new HttpContextAccessor();
        var previous = accessor.HttpContext;
        try
        {
            var context = new DefaultHttpContext();
            context.Request.Method = "POST";
            var metadata = new ControllerActionDescriptor { MethodInfo = GetType().GetMethod(nameof(Sample))! };
            var template = RoutePatternFactory.Parse("api/sample/read");
            context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, template, 0, new EndpointMetadataCollection(metadata), "sample"));
            accessor.HttpContext = context;
            var entry = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = storedRoute };
            Assert.Equal(expected, ApplicationAuthorizationService.IsDeclaredReadAction(entry));
        }
        finally
        {
            accessor.HttpContext = previous;
        }
    }
}
