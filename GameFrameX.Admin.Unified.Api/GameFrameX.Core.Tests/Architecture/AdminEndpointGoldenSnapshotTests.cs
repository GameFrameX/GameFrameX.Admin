using System.Net;
using GameFrameX.Core.Bootstrap;
using Microsoft.AspNetCore.TestHost;
using GameFrameX.Core.Api;
using GameFrameX.Web.Api.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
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
            Assert.Empty(action.ControllerTypeInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.RouteAttribute), false));
            Assert.Empty(action.ControllerTypeInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.ApiControllerAttribute), false));
            Assert.Empty(action.MethodInfo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.ActionNameAttribute), false));
            var permissionPath = MenuSeedRouteName.Template(action.ControllerTypeInfo.AsType(), action.MethodInfo);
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

    [Fact]
    public async Task SwaggerServesOnlyTheSharedDocumentPath()
    {
        using (var host = BuildHost())
        {
            host.UseHostSwaggerUi();
            await host.StartAsync();
            using (var client = host.GetTestClient())
            using (var document = await client.GetAsync("/swagger/v1/swagger.json"))
            using (var retired = await client.GetAsync("/swagger/web.api/swagger.json"))
            {
                Assert.Equal(HttpStatusCode.OK, document.StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, retired.StatusCode);
            }
        }
    }

    [Fact]
    public void OpenApiOperationsHaveDistinctNamesAndCoverEveryAction()
    {
        using (var host = BuildHost())
        {
            var document = host.Services.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>()
                .GetSwagger("v1");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in document.Paths)
            {
                foreach (var operation in path.Value.Operations!)
                {
                    var name = operation.Value.OperationId;
                    Assert.False(string.IsNullOrWhiteSpace(name));
                    Assert.True(names.Add(name), $"重复的 operationId {name}，接口 {operation.Key} {path.Key}");
                }
            }

            Assert.Equal(Actions.Value.Length, names.Count);
        }
    }

    internal static readonly Lazy<ControllerActionDescriptor[]> Actions = new(() =>
    {
        using (var host = BuildHost())
        {
            return host.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
                .OfType<ControllerActionDescriptor>()
                .ToArray();
        }
    });

    private static WebApplication BuildHost()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Web.Api.Startup).Assembly.GetName().Name
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddAdminControllers();
        Web.Api.Startup.AddAdminSwagger(builder.Services);
        return builder.Build();
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find GameFrameX.Admin.Unified.slnx.");
    }
}