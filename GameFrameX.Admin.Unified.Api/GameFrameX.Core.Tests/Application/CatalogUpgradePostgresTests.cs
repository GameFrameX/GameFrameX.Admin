using System.Net;
using System.Text.Json;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Const;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实目录启动同步、旧授权和菜单缓存的 PostgreSQL 回归。</summary>
[Collection("MenuSeedCatalog")]
public sealed class CatalogUpgradePostgresTests
{
    private sealed record ExpectedBinding(string Route, string Owner);

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture() : base(true, "catalog_upgrade")
        {
        }
    }

    [SkippableFact]
    public async Task Startup_RetiresOldBindingWithoutTransferringGrant_AndReloadsCacheIdempotently()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.InitializeAsync();
            fixture.EnsureAvailable();
            var db = fixture.Database.Db;
            var key = "permission:auto:file:uploadfilefrombase64";
            var oldId = StableSeedId.Menu(key);
            var endpoint = await db.Queryable<GlobalApiEndpointEntity>().SingleAsync(row => row.RoutePath == "api/file/uploadfilefrombase64");
            var target = StableSeedId.Menu("systemFile:uploadFileFromBase64");
            await db.Deleteable<GlobalMenuEndpointEntity>().Where(row => row.EndpointId == endpoint.Id).ExecuteCommandAsync();
            await db.Insertable(new GlobalMenuEntity
            {
                Id = oldId, Pid = StableSeedId.Menu("route:systemUserCenter"),
                Key = key, Title = key, Type = MenuTypeEnum.Button, IsHide = true, IsEnabled = true, IsDeleted = false
            }).ExecuteCommandAsync();
            await db.Insertable(new GlobalMenuEndpointEntity { EndpointId = endpoint.Id, MenuId = oldId, IsAuto = true }).ExecuteCommandAsync();
            var role = await fixture.Database.SeedRoleAsync("UPGRADE", RoleUsageEnum.ApplicationTemplate, false, oldId);
            await fixture.Database.SeedMembershipAsync(fixture.ApplicationA, AuthorizationPipelineDatabase.Outsider, role);

            async Task<string> Grants()
            {
                return JsonSerializer.Serialize(await db.Queryable<RoleMenuEntity>().OrderBy(row => row.Id).ToListAsync());
            }

            var beforeGrants = await Grants();
            using (var scope = fixture.App.Services.CreateScope())
            {
                var cache = scope.ServiceProvider.GetRequiredService<SystemCacheService>();
                cache.Set(CacheConst.KeyUserMenu + "upgrade", "old");
                cache.Set(CacheConst.KeyUserButton + "upgrade", "old");
                await fixture.ReloadEndpointCatalogAsync();
                Assert.Null(cache.Get<string>(CacheConst.KeyUserMenu + "upgrade"));
                Assert.Null(cache.Get<string>(CacheConst.KeyUserButton + "upgrade"));
                var map = cache.Get<Dictionary<string, EndpointPermissionEntry>>(CacheConst.KeyEndpointByRoute);
                Assert.Equal(new[] { target }, map["POST api/file/uploadfilefrombase64"].BoundMenuIds.ToArray());
                Assert.DoesNotContain(MenuSeedCatalog.AllDefinitions, definition => definition.Key == key);
                Assert.Equal(beforeGrants, await Grants());
                foreach (var binding in new ExpectedBinding[]
                         {
                             new("POST api/gameplayer/select", "gamePlayerEntity:page"),
                             new("POST api/gameplayer/selectstring", "gamePlayerEntity:page"),
                             new("POST api/gameareaclassify/selectstring", "gameAreaClassifyEntity:select"),
                             new("POST api/globallanguage/selectstring", "globalLanguage:selectString"),
                             new("POST api/systemdatabase/deletecolumn", "systemDatabase:deleteColumn"),
                             new("GET api/systemjob/jobclusterlist", "systemJob:jobClusterList")
                         })
                {
                    Assert.Equal(StableSeedId.Menu(binding.Owner), Assert.Single(map[binding.Route].BoundMenuIds));
                }

                Assert.DoesNotContain("POST api/gameplayerorder/add", map.Keys);
                Assert.DoesNotContain(MenuSeedCatalog.AllDefinitions, menu => menu.Key.StartsWith("permission:auto:"));
                var snapshot = await Snapshot();
                await fixture.ReloadEndpointCatalogAsync();
                Assert.Equal(snapshot, await Snapshot());
                Assert.Equal(beforeGrants, await Grants());

                var reserved = MenuSeedCatalog.SuperAdminOnlySubtreeMenuIds;
                var readable = MenuSeedCatalog.AdminReadableSuperAdminOnlyMenuIds;
                var systemRole = await db.Queryable<RoleEntity>().SingleAsync(row => row.Code == CommonConst.SysAdminRole);
                var sysGrants = (await db.Queryable<RoleMenuEntity>().Where(row => row.RoleId == systemRole.Id).Select(row => row.MenuId).ToListAsync()).ToHashSet();
                foreach (var protectedKey in ProtectedKeys)
                {
                    var id = StableSeedId.Menu(protectedKey);
                    Assert.Contains(id, reserved);
                    Assert.DoesNotContain(id, readable);
                    Assert.DoesNotContain(id, sysGrants);
                }

                async Task<string> Snapshot()
                {
                    return JsonSerializer.Serialize(new
                    {
                        menus = await db.Queryable<GlobalMenuEntity>().ClearFilter().OrderBy(row => row.Id).ToListAsync(),
                        endpoints = await db.Queryable<GlobalApiEndpointEntity>().ClearFilter().OrderBy(row => row.Id).ToListAsync(),
                        bindings = await db.Queryable<GlobalMenuEndpointEntity>().ClearFilter().OrderBy(row => row.Id).ToListAsync()
                    });
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static readonly string[] ProtectedKeys =
    {
        "systemJob:addJobTrigger",
        "systemJob:cancelSleep",
        "systemJob:deleteJobTrigger",
        "systemJob:jobClusterList",
        "systemJob:jobTriggerList",
        "systemJob:pauseAllJob",
        "systemJob:pauseJob",
        "systemJob:pauseTrigger",
        "systemJob:persistAll",
        "systemJob:runJob",
        "systemJob:startAllJob",
        "systemJob:startJob",
        "systemJob:startTrigger",
        "systemJob:updateJobTrigger",
        "globalLanguage:selectString",
        "globalPlatform:selectString",
        "systemConfig:batchDelete",
        "systemConfig:detail",
        "systemConfig:page",
        "globalDictionaryType:detail",
        "systemDictionaryType:page",
        "globalDictionaryType:setStatus",
        "systemEmailProvider:detail",
        "systemOpenAccess:createSecret",
        "globalChannelDefinition:page",
        "systemMenu:list",
        "globalChannelDefinition:add",
        "globalChannelDefinition:delete",
        "globalChannelDefinition:detail",
        "globalChannelDefinition:update"
    };
}