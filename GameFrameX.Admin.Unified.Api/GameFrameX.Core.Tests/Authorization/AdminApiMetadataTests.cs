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

public sealed class AdminApiMetadataTests
{
    [Theory]
    [InlineData(typeof(SystemAuthController), nameof(SystemAuthController.LoginAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(SystemAuthController), nameof(SystemAuthController.GetUserInfoAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.GetLoginMenuTreeAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.GetOwnButtonPermListAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.GetOwnMenuIdListAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(FileController), nameof(FileController.UploadAvatarAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(FileController), nameof(FileController.PlatformPageAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(FileController), nameof(FileController.UploadFileAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(FileController), nameof(FileController.PageAsync), ApplicationHeaderRequirement.Required)]
    [InlineData(typeof(FileController), nameof(FileController.ExportDownloadAsync), ApplicationHeaderRequirement.Required)]
    public void ApplicationHeader_FollowsAuthorizationMetadata(Type service, string method, ApplicationHeaderRequirement expected)
    {
        var action = new ControllerActionDescriptor { MethodInfo = service.GetMethod(method)! };
        Assert.Equal(expected, AdminApiEndpointMetadata.GetAuthorization(action).ApplicationHeader);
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
        var methods = AdminApiEndpointMetadata.GetHttpMethods(new object[] { new HttpMethodMetadata(new[] { "GET" }) });

        Assert.Equal(new[] { "GET" }, methods);
    }
}