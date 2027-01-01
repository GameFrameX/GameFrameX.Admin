using GameFrameX.Core.Api;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Architecture;

// 通过 MVC 实际发现、展开模板后的描述符冻结端点，避免在测试中重写 MVC 发现规则。
// 基线重生成：GFX_ADMIN_ENDPOINT_GOLDEN_UPDATE=1 dotnet test（仅限合法端点调整，须 diff 核对后重跑）。
public sealed class AdminEndpointGoldenSnapshotTests
{
    private static readonly string BaselinePath = Path.Combine(
        GetRepositoryRoot(),
        Path.Combine("GameFrameX.Core.Tests", "Architecture", "AdminEndpointGolden.baseline.txt"));

    [Fact]
    public void AdminEndpoints_MatchGoldenSnapshot()
    {
        var actualLines = BuildSnapshotLines().ToList();
        var actualText = string.Join(Environment.NewLine, actualLines);

        if (Environment.GetEnvironmentVariable("GFX_ADMIN_ENDPOINT_GOLDEN_UPDATE") == "1")
        {
            File.WriteAllText(BaselinePath, actualText + Environment.NewLine);
            Assert.Fail("基线已重写（GFX_ADMIN_ENDPOINT_GOLDEN_UPDATE=1），当前行数 " + actualLines.Count + "；请 diff 核对变化仅限合法端点调整后重跑。");
        }

        Assert.True(File.Exists(BaselinePath), "基线文件缺失：先以 GFX_ADMIN_ENDPOINT_GOLDEN_UPDATE=1 生成。");
        var expectedText = File.ReadAllText(BaselinePath).TrimEnd();
        Assert.Equal(expectedText, actualText);
    }

    [Fact]
    public void MenuPermissionPathsMatchMvcRoutes()
    {
        foreach (var action in Actions.Value)
        {
            var permissionPath = AdminApiRouteNaming.BuildRoutePath(action.ControllerTypeInfo.AsType(), action.MethodInfo);
            Assert.Equal(permissionPath.TrimStart('/'), action.AttributeRouteInfo!.Template);
        }
    }

    private static IEnumerable<string> BuildSnapshotLines()
    {
        return Actions.Value.Select(action =>
        {
            var verbs = action.ActionConstraints!.OfType<HttpMethodActionConstraint>()
                .SelectMany(constraint => constraint.HttpMethods).Order(StringComparer.Ordinal);
            return $"{action.ControllerTypeInfo.FullName}|{action.AttributeRouteInfo!.Template}|{string.Join(",", verbs)}";
        }).Order(StringComparer.Ordinal);
    }

    internal static readonly Lazy<ControllerActionDescriptor[]> Actions = new(() =>
    {
        var builder = WebApplication.CreateBuilder();
        var controllers = builder.Services.AddControllersWithViews().AddAdminServiceControllers();
        var parts = controllers.PartManager.ApplicationParts;
        parts.Clear();
        parts.Add(new AssemblyPart(typeof(GameFrameX.Application.Platform.Dictionary.GlobalDictionaryTypeService).Assembly));
        parts.Add(new AssemblyPart(typeof(IAdminApiController).Assembly));
        parts.Add(new AssemblyPart(typeof(AdminApiControllerConvention).Assembly));
        using (var host = builder.Build())
        {
            return host.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                .Where(action => typeof(IAdminApiController).IsAssignableFrom(action.ControllerTypeInfo))
                .ToArray();
        }
    });

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx"))) directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find GameFrameX.Admin.Unified.slnx.");
    }
}