using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Tests.HttpTesting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.GameLoginTicketKey;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameAnnouncement;
using GameFrameX.Client.Api.GameAccount;
using System.Reflection;
using GameFrameX.Application.PlayerCenter.GamePenalty;
using GameFrameX.Application.Platform.Dictionary;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Hub.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>锁定三宿主原生 MVC 路由、HTTP 方法和成功信封。</summary>
public sealed class ThreeHostApiRoutingContractTests
{
    [Theory]
    [InlineData(typeof(GlobalDictionaryTypeController), nameof(GlobalDictionaryTypeController.PageAsync), "api/globalDictionaryType/page", "POST")]
    [InlineData(typeof(GlobalDictionaryTypeController), nameof(GlobalDictionaryTypeController.GetListAsync), "api/globalDictionaryType/list", "GET")]
    [InlineData(typeof(SystemCacheController), nameof(SystemCacheController.GetKeysByPrefixKeyAsync), "api/systemCache/keysByPrefixKey/{prefixKey}", "GET")]
    [InlineData(typeof(GlobalDictionaryTypeController), nameof(GlobalDictionaryTypeController.AddDictionaryTypeAsync), "api/globalDictionaryType/add", "POST")]
    [InlineData(typeof(GamePenaltyController), nameof(GamePenaltyController.RevokeAsync), "api/gamePenalty/revoke", "POST")]
    public void AdminControllers_SampleEndpoints_MatchContractedRouteAndVerb(Type controllerType, string methodName, string expectedTemplate, string expectedVerb)
    {
        var action = Assert.Single(AdminEndpointGoldenSnapshotTests.Actions.Value,
            item => item.ControllerTypeInfo.AsType() == controllerType && item.MethodInfo.Name == methodName);
        Assert.Equal(expectedTemplate, action.AttributeRouteInfo!.Template);
        var constraint = Assert.Single(action.ActionConstraints!.OfType<HttpMethodActionConstraint>());
        Assert.Contains(expectedVerb, constraint.HttpMethods);
    }

    // ============ Client / Hub host：显式 token 路由声明（附录 A 表 - / H1-H5） ============

    [Fact]
    public void ClientHub_BaseControllers_DeclareTokenRouteTemplate()
    {
        // ：Hub 本地 BaseController 副本已回收，token 路由模板唯一来源为 Core 共享版，Client/Hub 控制器经继承链取用
        AssertTokenRoute(typeof(Service.BaseController));
        AssertTokenRoute(typeof(PackageBuildReportController));
    }

    [Fact]
    public void Client_ContractControllers_InheritSingleTokenRoute()
    {
        AssertTokenRoute(typeof(GameAnnouncementServiceController));
        AssertTokenRoute(typeof(GameFrameX.Client.Api.GameAccount.Session.GameAccountController));
        AssertTokenRoute(typeof(GameFrameX.Client.Api.GamePlayerOrder.Session.GamePlayerOrderController));
        AssertTokenRoute(typeof(GameFrameX.Client.Api.GamePlayer.GamePlayerController));
    }

    [Fact]
    public void Hub_MachineChannels_UseOpenAccessAuthentication()
    {
        // ：Hub 仅保留机器通道，两个控制器均由 GameAppOpenAccessAuthMiddleware 使用 HMAC 鉴权；JWT 不应进入信任域。
        Assert.False(typeof(Service.BaseController).IsDefined(typeof(AuthorizeAttribute), true));
        Assert.True(typeof(FeatureSwitchSyncController).IsDefined(typeof(AllowAnonymousAttribute), false));
        Assert.True(typeof(PackageBuildReportController).IsDefined(typeof(AllowAnonymousAttribute), false));
    }

    [Fact]
    public void Hub_ExposesOnlyMachineChannelControllers()
    {
        // 与 MVC ControllerFeatureProvider.IsController 同规则：公开、非抽象、非泛型，
        // 且类名以 Controller 结尾或标注 [Controller]；不再按命名空间/ControllerBase 过滤，
        // 避免 Hub 意外暴露的控制器被跳过（CodeRabbit PR #25）。
        var controllerNames = typeof(PackageBuildReportController).Assembly
            .GetTypes()
            .Where(type => type.IsPublic && !type.IsAbstract && !type.IsGenericType)
            .Where(type => type.IsDefined(typeof(ControllerAttribute), false)
                           || type.Name.EndsWith("Controller", StringComparison.Ordinal))
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[] { nameof(FeatureSwitchSyncController), nameof(PackageBuildReportController) }.Order(StringComparer.Ordinal),
            controllerNames);
    }

    [Theory]
    [InlineData(typeof(GameAccountController), nameof(GameAccountController.Register), "POST", null)]
    [InlineData(typeof(GameAnnouncementServiceController), nameof(GameAnnouncementServiceController.List), "GET", null)]
    [InlineData(typeof(GameWebShopController), nameof(GameWebShopController.NotifyWebShop), "GET", "~/{appId:long:min(1)}/{packageId:long:min(1)}/[action]")]
    [InlineData(typeof(GamePlayerOrderController), nameof(GamePlayerOrderController.Create), "POST", null)]
    [InlineData(typeof(GamePlayerOrderController), nameof(GamePlayerOrderController.QueryOrder), "POST", null)]
    [InlineData(typeof(GamePlayerOrderController), nameof(GamePlayerOrderController.ListPendingOrders), "POST", null)]
    [InlineData(typeof(GameLoginTicketKeyController), nameof(GameLoginTicketKeyController.PublicKeys), "GET", null)]
    [InlineData(typeof(FeatureSwitchSyncController), nameof(FeatureSwitchSyncController.Sync), "POST", null)]
    [InlineData(typeof(PackageBuildReportController), nameof(PackageBuildReportController.Report), "POST", null)]
    public void ClientHub_SampleEndpoints_DeclareExplicitVerbAndTemplate(Type controllerType, string methodName, string expectedVerb, string? expectedTemplate)
    {
        var method = controllerType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.NotNull(method);

        var attribute = Assert.Single(method.GetCustomAttributes(typeof(HttpMethodAttribute), true).OfType<HttpMethodAttribute>());
        Assert.Contains(expectedVerb, attribute.HttpMethods);
        Assert.Equal(expectedTemplate, attribute.Template);
    }

    [Fact]
    public void Client_PlayerOrderSessionEntry_UsesDedicatedController_SignedRoutesStayMachineEntry()
    {
        var sessionActions = typeof(GameFrameX.Client.Api.GamePlayerOrder.Session.GamePlayerOrderController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.IsDefined(typeof(HttpPostAttribute), true))
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "CreateWithSession", "ListPendingOrdersWithSession", "QueryOrderWithSession" }, sessionActions);
        var mvcActions = typeof(GamePlayerOrderController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.IsDefined(typeof(HttpMethodAttribute), true))
            .Select(method => method.Name)
            .ToArray();
        Assert.DoesNotContain(mvcActions, action => action.EndsWith("WithSession", StringComparison.Ordinal));
        Assert.All(new[] { nameof(GamePlayerOrderController.Create), nameof(GamePlayerOrderController.QueryOrder), nameof(GamePlayerOrderController.ListPendingOrders) },
            action => Assert.Contains(action, mvcActions));
    }

    // ============ 信封成功语义三边一致（契约） ============

    [Fact]
    public void EnvelopeSuccessCode_IsZeroAcrossThreeHosts()
    {
        // Foundation 层：三 host 共用同一信封类型
        Assert.Equal(0, HttpJsonResultData<object>.Success(new object()).Code);
        // Client / Hub / Game：成功信封直接走 Foundation Success 出口（旧三 host ResultCode 的 Ok 成员已随 统一错误码退役）
        Assert.Equal(0, HttpJsonResultData<object>.Success().Code);
        Assert.Equal(0, HttpJsonResultData<string>.Success().Code);
    }

    [Fact]
    public void SharedHost_RespectsDeclaredHttpMethods()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddHostControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.FeatureProviders.Add(new IsolatedControllerHost<InferenceController>());
        });

        using (var host = builder.Build())
        {
            host.MapControllers();
            var routes = ((IEndpointRouteBuilder)host).DataSources.SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>().ToDictionary(endpoint => endpoint.RoutePattern.RawText!,
                    endpoint => Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods));
            Assert.Equal(3, routes.Count);
            Assert.Equal("GET", routes["api/Inference/GetDetail"]);
            Assert.Equal("POST", routes["api/Inference/Create"]);
            Assert.Equal("POST", routes["api/Inference/GetReport"]);
        }
    }

    private sealed class InferenceController : Service.BaseController
    {
        [HttpGet]
        public Task GetDetailAsync() => Task.CompletedTask;

        [HttpPost]
        public Task CreateAsync() => Task.CompletedTask;

        [HttpPost]
        public Task GetReportAsync() => Task.CompletedTask;
    }

    private static void AssertTokenRoute(Type baseControllerType)
    {
        var route = baseControllerType.GetCustomAttributes(typeof(RouteAttribute), true).OfType<RouteAttribute>().Single();
        Assert.Equal("api/[controller]/[action]", route.Template);
    }
}