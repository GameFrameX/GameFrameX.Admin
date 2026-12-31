using GameFrameX.Client.Api.GamePlayer;
using GameFrameX.Core.Hub;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Hub.Api.Controllers;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using GameFrameX.Core.Tests.HttpTesting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class ControllerRegistrationTests
{
    [Fact]
    public void HttpHandlers_AreDiscoveredThroughControllers()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var violations = new List<string>();
        foreach (var file in directory.EnumerateFiles("*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(directory.FullName, file.FullName).Replace('\\', '/');
            if (relative.Split('/').Any(part => part is "bin" or "obj" or ".sonarqube"))
            {
                continue;
            }

            var source = File.ReadAllText(file.FullName);
            if (!source.Contains("Map", StringComparison.Ordinal) && !source.Contains("RouteEndpoint", StringComparison.Ordinal)
                && !source.Contains("Run", StringComparison.Ordinal) && !source.Contains("Request.Path", StringComparison.Ordinal))
            {
                continue;
            }

            var healthTest = relative == "GameFrameX.Core.Tests/Integration/ClientApiTestHostTests.cs";
            foreach (var line in FindRegistrations(source, healthTest))
            {
                violations.Add($"{relative}:{line}");
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void BackgroundWorkAndLocalFunctions_AreNotHttpEndpoints()
    {
        Assert.Empty(FindRegistrations("Task.Run(work); Run(database, id); GameFrameX.Application.Platform.CredentialEncryptionMigration.Run(database, false);", false));
    }

    [Theory]
    [InlineData("app.MapGet(\"/health\", handler);")]
    [InlineData("app.MapPost(path, handler);")]
    [InlineData("group.MapPut(path, handler);")]
    [InlineData("app.MapPatch(path, handler);")]
    [InlineData("MapDelete(path, handler);")]
    [InlineData("EndpointRouteBuilderExtensions.MapMethods(app, path, methods, handler);")]
    [InlineData("app.Map(path, handler);")]
    [InlineData("app.MapGroup(path);")]
    [InlineData("app.UseWhen(c => c.Request.Path == path, branch => branch.Run(handler));")]
    [InlineData("app.Run(context => context.Response.WriteAsync(value));")]
    [InlineData("using static Microsoft.AspNetCore.Builder.RunExtensions; Run(branch, handler);")]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path == path) { await context.Response.WriteAsync(value); return; } await next(); });")]
    [InlineData("app.MapFallback(handler);")]
    [InlineData("new RouteEndpointBuilder(handler, pattern, 0);")]
    public void ExplicitRegistration_IsRejectedEvenWithVariablePath(string source)
    {
        Assert.Single(FindRegistrations(source, false));
    }

    private static IEnumerable<int> FindRegistrations(string source, bool healthTest)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var staticRun = root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(directive =>
            directive.StaticKeyword.ValueText == "static" && directive.Name?.GetLastToken().ValueText == "RunExtensions");
        foreach (var node in root.DescendantNodes())
        {
            if (node is ObjectCreationExpressionSyntax creation &&
                creation.Type.GetLastToken().ValueText is "RouteEndpoint" or "RouteEndpointBuilder")
            {
                // 单元测试给 HttpContext 注入路由元数据，未向宿主注册请求处理器。
                if (creation.Parent?.Parent?.Parent is InvocationExpressionSyntax assignment &&
                    assignment.Expression is MemberAccessExpressionSyntax member && member.Name.Identifier.ValueText == "SetEndpoint")
                {
                    continue;
                }

                yield return creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            }

            if (node is not InvocationExpressionSyntax invocation)
            {
                continue;
            }

            var method = invocation.Expression switch
            {
                MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
                SimpleNameSyntax name => name.Identifier.ValueText,
                _ => string.Empty
            };
            var first = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
            if (method == "MapGet" && healthTest && first is LiteralExpressionSyntax literal && literal.Token.ValueText == "/health")
            {
                continue;
            }

            // 对象映射的首参是目标属性选择器，路由的首参是路径或端点构建器。
            if (method == "Map" && first is LambdaExpressionSyntax)
            {
                continue;
            }

            // 离线凭证迁移的静态 Run 接受数据库与执行标记，不注册 HTTP 处理器。
            if (method == nameof(GameFrameX.Application.Platform.CredentialEncryptionMigration.Run) &&
                invocation.Expression is MemberAccessExpressionSyntax migration &&
                migration.Expression.ToString() == typeof(GameFrameX.Application.Platform.CredentialEncryptionMigration).FullName)
            {
                continue;
            }

            // 分支中的终止处理器同样能发布 HTTP 接口。保留应用启动、后台任务与异常处理分支。
            if (method == "Run" && first != null && (invocation.Expression is not SimpleNameSyntax || staticRun) &&
                !(invocation.Expression is MemberAccessExpressionSyntax target && target.Expression.GetLastToken().ValueText == "Task") &&
                !invocation.Ancestors().OfType<InvocationExpressionSyntax>().Any(parent =>
                    parent.Expression is MemberAccessExpressionSyntax outer && outer.Name.Identifier.ValueText == "UseExceptionHandler"))
            {
                yield return invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            }

            if (method is "Use" or "UseWhen" && invocation.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                    .Any(access => access.Name.Identifier.ValueText == "Path" && access.Expression.GetLastToken().ValueText == "Request") &&
                invocation.DescendantNodes().OfType<SimpleNameSyntax>().Any(name =>
                    name.Identifier.ValueText is "WriteAsync" or "WriteAsJsonAsync" or "SendFileAsync" or "ExecuteAsync"))
            {
                yield return invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            }

            if (method is "Map" or "MapGet" or "MapPost" or "MapPut" or "MapPatch" or "MapDelete" or "MapMethods"
                or "MapHead" or "MapOptions" or "MapTrace" or "MapConnect" or "MapGroup" or "MapFallback" or "MapWhen")
            {
                yield return invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            }
        }
    }

    [Theory]
    [InlineData(typeof(GamePlayerController))]
    [InlineData(typeof(PackageBuildReportController))]
    [InlineData(typeof(GameWebShopOrderService))]
    public async Task ProductionEndpointConfigurations_ExposeUniqueControllerMethods(Type anchor)
    {
        var endpoints = await CollectProductionEndpointsAsync(anchor);
        var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(endpoints, endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType() == anchor);
        var probes = new HashSet<string> { "/health", "/health/live", "/health/ready" };
        foreach (var endpoint in endpoints)
        {
            if (endpoint.DisplayName == "Health checks" && probes.Remove(endpoint.RoutePattern.RawText!))
            {
                continue;
            }

            if (endpoint.Metadata.GetMetadata<HubMetadata>() is { } hub)
            {
                Assert.Equal(typeof(GameWebShopOrderService), anchor);
                Assert.Equal(typeof(OnlineUserHub), hub.HubType);
                Assert.NotNull(endpoint.Metadata.GetMetadata<IAuthorizeData>());
                continue;
            }

            Assert.NotNull(endpoint.Metadata.GetMetadata<ControllerActionDescriptor>());
            var methods = Assert.IsType<HttpMethodMetadata>(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()).HttpMethods;
            Assert.NotEmpty(methods);
            foreach (var method in methods)
            {
                var key = $"{method} {endpoint.RoutePattern.RawText}";
                Assert.True(routes.Add(key), key);
            }
        }

        Assert.Empty(probes);
    }

    internal static async Task<RouteEndpoint[]> CollectProductionEndpointsAsync(Type anchor)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddHealthChecks();
        builder.Services.AddSignalR();
        var controllers = anchor == typeof(GameWebShopOrderService)
            ? builder.Services.AddControllersWithViews().AddAdminServiceControllers()
            : builder.Services.AddHostControllers();
        controllers.PartManager.ApplicationParts.Clear();
        controllers.PartManager.ApplicationParts.Add(new AssemblyPart(anchor.Assembly));
        if (anchor == typeof(GameWebShopOrderService))
        {
            controllers.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(HostBootstrapMvcExtensions).Assembly));
            controllers.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(AdminApiControllerConvention).Assembly));
        }

        await using (var host = builder.Build())
        {
            if (anchor == typeof(GameWebShopOrderService))
            {
                GameFrameX.Web.Api.Startup.ConfigureEndpoints(host);
            }
            else if (anchor == typeof(PackageBuildReportController))
            {
                GameFrameX.Hub.Api.Program.ConfigureEndpoints(host);
            }
            else
            {
                GameFrameX.Client.Api.Program.ConfigureEndpoints(host);
            }

            await host.StartAsync();
            return host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        }
    }

    [Fact]
    public async Task TestReceivers_KeepControllersAndHandlersIsolated()
    {
        var dispatch = WebApplication.CreateBuilder();
        var delivery = WebApplication.CreateBuilder();
        dispatch.WebHost.UseTestServer();
        delivery.WebHost.UseTestServer();
        await using (var first = IsolatedControllerHost<RemoteDispatchTestController>.Build<RequestDelegate>(dispatch,
            context => context.Response.WriteAsync("dispatch")))
        await using (var second = IsolatedControllerHost<PlayerDeliveryTestController>.Build<RequestDelegate>(delivery,
            context => context.Response.WriteAsync("delivery")))
        {
            await Task.WhenAll(first.StartAsync(), second.StartAsync());
            foreach (var host in new[] { first, second })
            {
                var endpoint = Assert.Single(host.Services.GetRequiredService<EndpointDataSource>().Endpoints);
                Assert.NotNull(endpoint.Metadata.GetMetadata<ControllerActionDescriptor>());
                Assert.Equal("POST", Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods));
            }

            using (var firstClient = first.GetTestClient())
            using (var secondClient = second.GetTestClient())
            {
                const string path = "/game/api/req_player_send_item";
                using (var firstResponse = await firstClient.PostAsync(path, null))
                using (var secondResponse = await secondClient.PostAsync(path, null))
                using (var wrongMethod = await secondClient.GetAsync(path))
                using (var unknown = await secondClient.PostAsync("/other", null))
                {
                    Assert.Equal("dispatch", await firstResponse.Content.ReadAsStringAsync());
                    Assert.Equal("delivery", await secondResponse.Content.ReadAsStringAsync());
                    Assert.Equal(global::System.Net.HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
                    Assert.Equal(global::System.Net.HttpStatusCode.NotFound, unknown.StatusCode);
                }
            }
        }
    }
}
