using System.Net;
using System.Reflection;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.Authorization.Fixtures;
using GameFrameX.Entity.Global;
using GameFrameX.Web.Api.ApiRouting;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using SqlSugar;

namespace GameFrameX.Core.Tests.Authorization;

/// <summary>
/// 目录同步的既有判据：显式绑定接替自动绑定、软删行复活、孤儿停用、未知端点对超管同样拒绝；
/// 正式模式对冲突契约在写库前阻断，目录不发布半成品。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class ApiEndpointCatalogSyncBehaviorTests : AuthorizationPipelineTestSuite.PipelineFixture, IClassFixture<ApiEndpointCatalogSyncBehaviorTests>
{
    private const string AutoRoute = "api/authorizationprobe/auto";

    private const string AutoKey = "permission:auto:authorizationprobe:auto";

    private sealed record BindingView(long MenuId, bool IsAuto, bool? BindingDeleted, bool? MenuDeleted, bool? MenuEnabled, string? MenuKey);

    private async Task<List<BindingView>> BindingsAsync(string route)
    {
        var endpoint = await Database.Db.Queryable<GlobalApiEndpointEntity>().Where(row => row.RoutePath == route && row.HttpMethod == "POST").FirstAsync();
        Assert.NotNull(endpoint);
        var rows = await Database.Db.Queryable<GlobalMenuEndpointEntity, GlobalMenuEntity>((binding, menu) => binding.MenuId == menu.Id)
            .Where((binding, menu) => binding.EndpointId == endpoint.Id)
            .Select((binding, menu) => new { binding.MenuId, binding.IsAuto, binding.IsDeleted, MenuDeleted = (bool?)menu.IsDeleted, MenuEnabled = (bool?)menu.IsEnabled, menu.Key })
            .ToListAsync();
        return rows.Select(r => new BindingView(r.MenuId, r.IsAuto, r.IsDeleted, r.MenuDeleted, r.MenuEnabled, r.Key)).ToList();
    }

    private async Task<EndpointPermissionEntry> CacheEntryAsync()
    {
        using var scope = App.Services.CreateScope();
        var map = await scope.ServiceProvider.GetRequiredService<GameFrameX.Core.Service.Menu.GlobalMenuService>().GetEndpointPermissionMapAsync();
        return map["POST " + AutoRoute];
    }

    [SkippableFact]
    public async Task A10_A15_ExplicitBindingReplacesAutoBinding_AndAutoBindingIsRestoredWhenExplicitIsRemoved()
    {
        var autoMenuId = GameFrameX.Core.Const.MenuSeed.StableSeedId.Menu(AutoKey);
        var initial = await BindingsAsync(AutoRoute);
        var autoBinding = Assert.Single(initial, b => b.IsAuto);
        Assert.False(autoBinding.BindingDeleted);
        Assert.Equal(autoMenuId, autoBinding.MenuId);
        Assert.Equal(new HashSet<long> { autoMenuId }, (await CacheEntryAsync()).BoundMenuIds);

        // 显式接替：给端点追加显式按钮绑定后重新同步，自动绑定与自动按钮都退场，目录只剩显式绑定。
        var endpoint = await Database.Db.Queryable<GlobalApiEndpointEntity>().Where(row => row.RoutePath == AutoRoute && row.HttpMethod == "POST").FirstAsync();
        await Database.Db.Insertable(new GlobalMenuEndpointEntity { MenuId = AuthorizationPipelineDatabase.MailButton, EndpointId = endpoint.Id, IsAuto = false, IsDeleted = false, IsEnabled = true, }).ExecuteCommandAsync();
        await ReloadEndpointCatalogAsync();
        var replaced = await BindingsAsync(AutoRoute);
        Assert.Equal(AuthorizationPipelineDatabase.MailButton, Assert.Single(replaced, b => !b.IsAuto).MenuId);
        var retired = Assert.Single(replaced, b => b.IsAuto);
        Assert.True(retired.BindingDeleted);
        Assert.True(retired.MenuDeleted);
        Assert.Equal(new HashSet<long> { AuthorizationPipelineDatabase.MailButton }, (await CacheEntryAsync()).BoundMenuIds);

        // 显式绑定被软删后重新同步：自动绑定与自动按钮恢复，目录只含自动按钮。
        await Database.Db.Updateable<GlobalMenuEndpointEntity>().SetColumns(binding => binding.IsDeleted == true)
            .Where(binding => binding.EndpointId == endpoint.Id && binding.IsAuto == false).ExecuteCommandAsync();
        await ReloadEndpointCatalogAsync();
        var restored = await BindingsAsync(AutoRoute);
        var revived = Assert.Single(restored, b => b.IsAuto);
        Assert.False(revived.BindingDeleted);
        Assert.False(revived.MenuDeleted);
        Assert.True(revived.MenuEnabled);
        Assert.Equal(new HashSet<long> { autoMenuId }, (await CacheEntryAsync()).BoundMenuIds);

        // 端点行被软删后重新同步：活端点复活并回到目录。
        await Database.Db.Updateable<GlobalApiEndpointEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == endpoint.Id).ExecuteCommandAsync();
        await ReloadEndpointCatalogAsync();
        var endpointRow = await Database.Db.Queryable<GlobalApiEndpointEntity>().Where(row => row.Id == endpoint.Id).FirstAsync();
        Assert.False(endpointRow.IsDeleted);
        Assert.True(endpointRow.IsEnabled);
        Assert.Equal(new HashSet<long> { autoMenuId }, (await CacheEntryAsync()).BoundMenuIds);

        // 孤儿：库里有、代码里没有的端点被停用并保留绑定，但不进入请求期目录。
        var orphan = new GlobalApiEndpointEntity { HttpMethod = "POST", RoutePath = "api/c418orphan/removed", IsEnabled = true, IsDeleted = false, IsOrphan = false };
        await Database.Db.Insertable(orphan).ExecuteCommandAsync();
        await Database.Db.Insertable(new GlobalMenuEndpointEntity { MenuId = AuthorizationPipelineDatabase.MailButton, EndpointId = orphan.Id, IsAuto = false, IsDeleted = false, IsEnabled = true, }).ExecuteCommandAsync();
        await ReloadEndpointCatalogAsync();
        var orphanRow = await Database.Db.Queryable<GlobalApiEndpointEntity>().Where(row => row.Id == orphan.Id).FirstAsync();
        Assert.True(orphanRow.IsOrphan);
        Assert.False(orphanRow.IsEnabled);
        Assert.NotEmpty(await Database.Db.Queryable<GlobalMenuEndpointEntity>().Where(binding => binding.EndpointId == orphan.Id).ToListAsync());
        using var scope = App.Services.CreateScope();
        var map = await scope.ServiceProvider.GetRequiredService<GameFrameX.Core.Service.Menu.GlobalMenuService>().GetEndpointPermissionMapAsync();
        Assert.False(map.ContainsKey("POST api/c418orphan/removed"));
    }

    [SkippableFact]
    public async Task A03_UnknownEndpoint_IsDeniedEvenForSuperAdministrator()
    {
        // 平台探针对超管原本放行；目录里没有该键时（例如目录尚未就绪或被清空），超管同样按未知端点拒绝，而不是放行。
        using var client = CreateClient();
        Assert.Equal(HttpStatusCode.OK, await PlatformProbeAsync(client));
        using (var scope = App.Services.CreateScope())
        {
            var cache = scope.ServiceProvider.GetRequiredService<SystemCacheService>();
            var current = cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute);
            var withoutProbe = new Dictionary<string, EndpointPermissionEntry>(current.Entries, StringComparer.OrdinalIgnoreCase);
            Assert.True(withoutProbe.Remove("POST " + PlatformRoute));
            cache.Set(CacheConst.KeyEndpointByRoute, new EndpointPermissionSnapshot { Version = current.Version + 1, Entries = withoutProbe });
        }

        Assert.Equal(HttpStatusCode.Forbidden, await PlatformProbeAsync(client));
        await ReloadEndpointCatalogAsync();
        Assert.Equal(HttpStatusCode.OK, await PlatformProbeAsync(client));
    }

    private async Task<HttpStatusCode> PlatformProbeAsync(HttpClient client)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/" + PlatformRoute, AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true);
        return response.StatusCode;
    }

    [SkippableFact]
    public async Task A03_FormalValidation_BlocksConflictingContractBeforeAnyWrite()
    {
        using var scope = App.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<SystemCacheService>();
        cache.Remove(CacheConst.KeyEndpointByRoute);
        var unclassified = BuildSync(cache, DescriptorFor(typeof(NoContractService), "Do", "POST", "api/c418fixture/nocontract/do"));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() => unclassified.StartAsync(CancellationToken.None));
        Assert.Contains("api/c418fixture/nocontract/do", missing.Message);
        Assert.False(await Database.Db.Queryable<GlobalApiEndpointEntity>().AnyAsync(row => row.RoutePath == "api/c418fixture/nocontract/do"));
        Assert.Null(cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute));

        var conflicting = BuildSync(cache,
            DescriptorFor(typeof(ExclusiveService), "Both", "POST", "api/c418fixture/exclusive/both"),
            DescriptorFor(typeof(ReadWithMixedService), "Query", "POST", "api/c418fixture/readmixed/query"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => conflicting.StartAsync(CancellationToken.None));
        Assert.Contains("api/c418fixture/exclusive/both", error.Message);
        Assert.Contains(typeof(ExclusiveService).FullName + "::Both", error.Message);
        Assert.Contains("api/c418fixture/readmixed/query", error.Message);
        Assert.Contains(AuthorizationContractResolver.ConflictExclusiveMarkers, error.Message);
        Assert.Contains(AuthorizationContractResolver.ConflictReadActionWithMixedScope, error.Message);
        Assert.False(await Database.Db.Queryable<GlobalApiEndpointEntity>().AnyAsync(row => row.RoutePath == "api/c418fixture/exclusive/both" || row.RoutePath == "api/c418fixture/readmixed/query"));
        Assert.Null(cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute));
    }

    private ApiEndpointCatalogSync BuildSync(SystemCacheService cache, params ControllerActionDescriptor[] descriptors)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IActionDescriptorCollectionProvider>(new FixedDescriptorProvider(descriptors));
        services.AddSingleton(Database.Db);
        services.AddScoped(typeof(SqlSugarRepository<>));
        services.AddSingleton(cache);
        services.AddLogging();
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        var logger = provider.GetRequiredService<ILogger<ApiEndpointCatalogSync>>();
        return new ApiEndpointCatalogSync(provider, logger);
    }

    private readonly List<ServiceProvider> _providers = new();

    internal static ControllerActionDescriptor DescriptorFor(Type type, string methodName, string method, string template)
    {
        var methodInfo = type.GetMethod(methodName)!;
        var metadata = new List<object>();
        metadata.AddRange(type.GetCustomAttributes(inherit: true));
        metadata.AddRange(methodInfo.GetCustomAttributes(inherit: true));
        metadata.Add(new HttpMethodMetadata(new[] { method }));
        return new ControllerActionDescriptor
        {
            MethodInfo = methodInfo,
            ControllerTypeInfo = IntrospectionExtensions.GetTypeInfo(type),
            ActionName = methodName,
            ControllerName = AdminApiRouteRules.GetControllerRouteSegment(type),
            AttributeRouteInfo = new AttributeRouteInfo { Template = template },
            EndpointMetadata = metadata,
        };
    }

    internal sealed class FixedDescriptorProvider : IActionDescriptorCollectionProvider
    {
        private readonly ActionDescriptorCollection _collection;

        public FixedDescriptorProvider(IEnumerable<ControllerActionDescriptor> descriptors)
        {
            _collection = new ActionDescriptorCollection(descriptors.Cast<ActionDescriptor>().ToList(), 1);
        }

        public ActionDescriptorCollection ActionDescriptors => _collection;

        public IChangeToken GetChangeToken() => new CancellationChangeToken(new CancellationToken(canceled: true));
    }
}
