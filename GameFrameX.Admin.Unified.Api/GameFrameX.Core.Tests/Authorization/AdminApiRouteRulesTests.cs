using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.File;
using GameFrameX.Core.Service.Menu;
using Microsoft.AspNetCore.Mvc.Controllers;
using GameFrameX.Application.Dashboard.GameHome;
using GameFrameX.Core.Service.Auth;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class AdminApiRouteRulesTests
{
    [Theory]
    [InlineData(typeof(SystemAuthService), nameof(SystemAuthService.LoginAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(SystemAuthService), nameof(SystemAuthService.GetUserInfoAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuService), nameof(GlobalMenuService.GetLoginMenuTreeAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuService), nameof(GlobalMenuService.GetOwnButtonPermListAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuService), nameof(GlobalMenuService.GetOwnMenuIdListAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(FileService), nameof(FileService.UploadAvatarAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(FileService), nameof(FileService.PlatformPageAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(FileService), nameof(FileService.UploadFileAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(FileService), nameof(FileService.PageAsync), ApplicationHeaderRequirement.Required)]
    [InlineData(typeof(FileService), nameof(FileService.ExportDownloadAsync), ApplicationHeaderRequirement.Required)]
    public void ApplicationHeader_FollowsAuthorizationMetadata(Type service, string method, ApplicationHeaderRequirement expected)
    {
        var action = new ControllerActionDescriptor { MethodInfo = service.GetMethod(method)! };
        Assert.Equal(expected, AdminApiEndpointMetadata.GetAuthorization(action).ApplicationHeader);
    }

    [Fact]
    public void ServiceName_BecomesLowerCamelControllerRoute()
    {
        Assert.Equal("systemAuth", AdminApiRouteRules.GetControllerRouteSegment(typeof(SystemAuthService)));
        Assert.Equal("gameHome", AdminApiRouteRules.GetControllerRouteSegment(typeof(GameHomeService)));
    }

    [Fact]
    public void DefaultGetAction_UsesGetAndDropsGetPrefix()
    {
        var method = typeof(SystemAuthService).GetMethod(nameof(SystemAuthService.GetCaptchaAsync))!;

        Assert.Equal("GET", AdminApiRouteRules.GetDefaultHttpMethod(method));
        Assert.Equal("captcha", AdminApiRouteRules.GetActionRouteSegment(method, null));
        Assert.Equal("api/systemAuth/captcha", AdminApiRouteRules.CombineRoute("systemAuth", "captcha", null));
    }

    [Fact]
    public void ExplicitHttpMethod_KeepsConfiguredActionName()
    {
        var method = typeof(GameHomeService).GetMethod(nameof(GameHomeService.GetOnlineAsync))!;
        var httpPost = method.GetCustomAttributes(typeof(HttpPostAttribute), true).OfType<HttpPostAttribute>().Single();

        Assert.Equal("getOnline", AdminApiRouteRules.GetActionRouteSegment(method, httpPost));
        Assert.Equal("api/gameHome/getOnline", AdminApiRouteRules.CombineRoute("gameHome", "getOnline", httpPost.Template));
    }

    [Fact]
    public void AbsoluteHttpRoute_StaysOutsideApiPrefix()
    {
        var method = typeof(SystemAuthService).GetMethod(nameof(SystemAuthService.SwaggerSubmitUrlAsync))!;
        var httpPost = method.GetCustomAttributes(typeof(HttpPostAttribute), true).OfType<HttpPostAttribute>().Single();

        Assert.Equal("/swagger/submitUrl", AdminApiRouteRules.CombineRoute("systemAuth", "swaggerSubmitUrl", httpPost.Template));
    }

    [Fact]
    public void OpenApiGroups_AreProjectOwned()
    {
        // Web.Api 自己的 OpenApi 文档收敛为单个 web.api；三个 Api 项目各自独立 Swagger、互不聚合，
        // 故 AdminOpenApiGroups 只描述 Web.Api 自身，不应出现 Hub/Client。
        Assert.Equal("web.api", AdminOpenApiGroups.WebGroup.Name);
        Assert.Equal("swagger/web.api/swagger.json", AdminOpenApiGroups.WebGroup.RouteTemplate);
    }

    [Fact]
    public void EndpointMetadata_UsesAspNetCoreHttpMethodMetadata()
    {
        var methods = AdminApiEndpointMetadata.GetHttpMethods(new object[] { new HttpMethodMetadata(new[] { "GET", }), });

        Assert.Equal(new[] { "GET", }, methods);
    }
}