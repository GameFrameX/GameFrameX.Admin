using System.Security.Claims;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Global;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace GameFrameX.Core.Tests.Authorization;

/// <summary>
/// 目录构建与作用域上下文：共享构建器与旧版两处内联构建逐键等价，预热与请求期刷新输出相同，快照带版本；
/// 类型化作用域访问保留各写入点的覆盖/沿用语义，失败路径不遗留成功标记。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class EndpointPermissionCatalogTests : AuthorizationPipelineTestSuite.PipelineFixture, IClassFixture<EndpointPermissionCatalogTests>
{
    /// <summary>旧版两处构建入口的内联实现，逐字保留作为对照基准。</summary>
    private static Dictionary<string, EndpointPermissionEntry> LegacyBuild(IEnumerable<GlobalApiEndpointEntity> endpoints, IEnumerable<GlobalMenuEndpointEntity> bindings)
    {
        var byEndpoint = bindings.GroupBy(b => b.EndpointId).ToDictionary(g => g.Key, g => g.Select(b => b.MenuId).ToHashSet());
        var map = new Dictionary<string, EndpointPermissionEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var ep in endpoints)
        {
            byEndpoint.TryGetValue(ep.Id, out var bound);
            map[ApiEndpointIdentity.ToEndpointKey(ep.HttpMethod, ep.RoutePath)] = new EndpointPermissionEntry
            {
                EndpointId = ep.Id,
                HttpMethod = ApiEndpointIdentity.NormalizeHttpMethod(ep.HttpMethod),
                RoutePath = ep.RoutePath,
                IsPublic = ep.IsPublic,
                IsAuthenticatedOnly = ep.IsAuthenticatedOnly,
                IsPlatformScoped = ep.IsPlatformScoped,
                BoundMenuIds = bound ?? new HashSet<long>(),
            };
        }

        return map;
    }

    /// <summary>去掉集合实例身份后的可比视图：绑定集合按排序后的标识串比较。</summary>
    private sealed record EntryView(string HttpMethod, string RoutePath, long EndpointId, bool IsPublic, bool IsAuthenticatedOnly, bool IsPlatformScoped, string BoundMenuIds);

    private static EntryView[] Normalize(Dictionary<string, EndpointPermissionEntry> map) => map.Values
        .OrderBy(e => e.HttpMethod, StringComparer.Ordinal).ThenBy(e => e.RoutePath, StringComparer.Ordinal)
        .Select(e => new EntryView(e.HttpMethod, e.RoutePath, e.EndpointId, e.IsPublic, e.IsAuthenticatedOnly, e.IsPlatformScoped, string.Join<long>(",", e.BoundMenuIds.OrderBy(v => v))))
        .ToArray();

    [Fact]
    public void Builder_EqualsLegacyInlineBuildOnSyntheticRows()
    {
        var endpoints = new[]
        {
            new GlobalApiEndpointEntity { Id = 1, HttpMethod = "post", RoutePath = "api/a/page", IsEnabled = true, IsDeleted = false, },
            new GlobalApiEndpointEntity { Id = 2, HttpMethod = "GET", RoutePath = "api/a/detail", IsPublic = true, IsEnabled = true, IsDeleted = false, },
            new GlobalApiEndpointEntity { Id = 3, HttpMethod = "POST", RoutePath = "api/a/soft", IsEnabled = true, IsDeleted = true, },
        };
        var bindings = new[]
        {
            new GlobalMenuEndpointEntity { EndpointId = 1, MenuId = 11, IsDeleted = false, }, new GlobalMenuEndpointEntity { EndpointId = 1, MenuId = 12, IsDeleted = false, },
            new GlobalMenuEndpointEntity { EndpointId = 3, MenuId = 13, IsDeleted = false, },
        };
        var live = endpoints.Where(e => e.IsEnabled == true).ToList();
        var liveBindings = bindings.Where(b => b.IsDeleted == false).ToList();

        var expected = Normalize(LegacyBuild(live, liveBindings));
        var actual = Normalize(EndpointPermissionCatalog.Build(live, liveBindings).Entries);

        Assert.Equal(expected, actual);
        var page = actual.Single(e => e.RoutePath == "api/a/page");
        Assert.Equal("POST", page.HttpMethod);
        Assert.Equal("11,12", page.BoundMenuIds);
        Assert.True(actual.Single(e => e.RoutePath == "api/a/detail").IsPublic);
        Assert.Equal(string.Empty, actual.Single(e => e.RoutePath == "api/a/detail").BoundMenuIds);
    }

    [Fact]
    public async Task WarmAndRefresh_PublishEquivalentSnapshots_WithIncreasingVersions()
    {
        using var scope = App.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<SystemCacheService>();
        var warmed = cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute);
        Assert.NotNull(warmed);
        Assert.True(warmed.Count > 0);
        var warmedVersion = warmed!.Version;

        var menuService = scope.ServiceProvider.GetRequiredService<GlobalMenuService>();
        menuService.InvalidateEndpointPermissionMap();
        Assert.Null(cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute));
        var refreshedMap = await menuService.GetEndpointPermissionMapAsync();
        var refreshed = cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute);
        Assert.NotNull(refreshed);
        Assert.True(refreshed!.Version > warmedVersion);
        Assert.Same(refreshed.Entries, refreshedMap);
        Assert.Equal(Normalize(warmed.Entries), Normalize(refreshed.Entries));
        // 再次读取命中缓存，不再重建，版本不变。
        await menuService.GetEndpointPermissionMapAsync();
        Assert.Equal(refreshed.Version, cache.Get<EndpointPermissionSnapshot>(CacheConst.KeyEndpointByRoute)!.Version);
    }

    [Fact]
    public void ScopeContext_PreservesOverwriteAndKeepFirstSemantics()
    {
        var context = new DefaultHttpContext();
        Assert.False(AuthorizedScopeContext.TryGetApplication(context, out _, out _));
        Assert.False(AuthorizedScopeContext.IsPlatform(context));

        AuthorizedScopeContext.MarkApplication(context, 7, "gameorder");
        Assert.True(AuthorizedScopeContext.TryGetApplication(context, out var applicationId, out var module));
        Assert.Equal(7, applicationId);
        Assert.Equal("gameorder", module);

        // 同请求多步：应用写入复核刷新应用号但沿用首次来源模块。
        AuthorizedScopeContext.MarkApplicationKeepingSource(context, 8, "inner");
        Assert.True(AuthorizedScopeContext.TryGetApplication(context, out applicationId, out module));
        Assert.Equal(8, applicationId);
        Assert.Equal("gameorder", module);
        // 读取复核覆盖来源模块。
        AuthorizedScopeContext.MarkApplication(context, 8, "gamemail");
        Assert.True(AuthorizedScopeContext.TryGetApplication(context, out applicationId, out module));
        Assert.Equal("gamemail", module);

        // 平台标记清除应用归属；应用标记也清除平台标记，二者不并存。
        AuthorizedScopeContext.MarkPlatform(context);
        Assert.True(AuthorizedScopeContext.IsPlatform(context));
        Assert.False(AuthorizedScopeContext.TryGetApplication(context, out _, out _));
        AuthorizedScopeContext.MarkApplicationKeepingSource(context, 9, "x");
        Assert.False(AuthorizedScopeContext.IsPlatform(context));
        Assert.True(AuthorizedScopeContext.TryGetApplication(context, out applicationId, out _));
        Assert.Equal(9, applicationId);

        // 原始 Items 键保持不变：既有审计与差异日志消费者读取的字段名不变。
        Assert.Equal(9L, context.Items["AuthorizedApplicationId"]);
        Assert.Equal("x", context.Items["AuthorizedSourceModule"]);
        Assert.False(context.Items.ContainsKey("AuthorizedPlatformAction"));
        Assert.False(AuthorizedScopeContext.TryGetApplication(null, out _, out _));
    }

    [Fact]
    public void RouteVerification_RequiresActualDescriptorMethodAndPath()
    {
        var context = new DefaultHttpContext();
        Assert.False(EndpointRouteVerification.MatchesDeclaredRoute(context, "POST", "api/a/page"));
        Assert.False(EndpointRouteVerification.MatchesDeclaredRoute(null, "POST", "api/a/page"));
        context.Request.Method = "POST";
        context.SetEndpoint(new Microsoft.AspNetCore.Routing.RouteEndpoint(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("api/A/Page"), 0, EndpointMetadataCollection.Empty, "x"));
        Assert.True(EndpointRouteVerification.MatchesDeclaredRoute(context, "post", "api/a/page"));
        Assert.False(EndpointRouteVerification.MatchesDeclaredRoute(context, "GET", "api/a/page"));
        Assert.False(EndpointRouteVerification.MatchesDeclaredRoute(context, "POST", "api/a/detail"));
        context.User = new ClaimsPrincipal();
        Assert.True(EndpointRouteVerification.MatchesDeclaredRoute(context, "POST", "/api/a/page/"));
    }
}
