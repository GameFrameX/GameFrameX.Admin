using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.File;
using GameFrameX.Core.Service.Menu;
using Microsoft.AspNetCore.Mvc.Controllers;
using GameFrameX.Application.Dashboard.GameHome;
using GameFrameX.Core.Service.Auth;
using GameFrameX.Web.Api.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class AdminApiMetadataTests
{
    [Theory]
    [InlineData(typeof(SystemAuthController), nameof(SystemAuthController.LoginAsync), ApplicationHeaderRequirement.None)]
    [InlineData(typeof(SystemAuthController), nameof(SystemAuthController.UserInfoAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.LoginMenuTreeAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.OwnButtonPermListAsync), ApplicationHeaderRequirement.Optional)]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.OwnMenuIdListAsync), ApplicationHeaderRequirement.Optional)]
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
    public void EndpointMetadata_UsesAspNetCoreHttpMethodMetadata()
    {
        var methods = AdminApiEndpointMetadata.GetHttpMethods(new object[] { new HttpMethodMetadata(new[] { "GET" }) });

        Assert.Equal(new[] { "GET" }, methods);
    }
}