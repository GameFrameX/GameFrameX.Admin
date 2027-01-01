using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.Menu.Dto;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.Application;

/// <summary>正式成员、平台角色与端点动作绑定共同决定菜单；每次切换及撤权均重新读取 PostgreSQL。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationMenuContextPostgresTests
{
    [SkippableFact]
    public async Task ExistingAccount_SwitchesMailOrderAndAuditScopes_ThenLosesRevokedApplication()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var reason), reason);
        using (var postgres = database!)
        {
            var config = postgres.BuildDbConfig("main", true);
            config.AopEvents = new global::SqlSugar.AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var host = new ApplicationTestHost(config))
            {
                await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "menu-root");
                await host.SeedBusinessUserAsync(ApplicationTestHost.Member, "menu-member");
                await host.SeedBusinessUserAsync(ApplicationTestHost.Outsider, "menu-outsider");
                var applicationA = await host.SeedApplicationAsync("MENU_A");
                var applicationB = await host.SeedApplicationAsync("MENU_B");
                await BindAsync(host, "gameMailEntity:page", "api/gameMail/page", false);
                await BindAsync(host, "gamePlayerOrder:page", "api/gamePlayerOrder/page", false);
                await BindAsync(host, "gamePlayerOrder:export", "api/gamePlayerOrder/export", false);
                await BindAsync(host, "systemLogOp:page", "api/logOperation/page", false);
                await BindAsync(host, "globalLogOperation:page", "api/globalLogOperation/page", true);
                await BindAsync(host, "application:add", "api/application/add", true);
                var mailRole = await host.SeedTemplateRoleAsync("menu_mail", Id("gameMailEntity:page"), Id("systemLogOp:page"));
                var orderRole = await host.SeedTemplateRoleAsync("menu_order", Id("gamePlayerOrder:page"));
                await host.GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.Member, mailRole);
                await host.GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member, orderRole);
                await host.Db.Insertable(new RoleEntity { Id = 84001, Code = "menu_platform", Name = "menu_platform", Usage = RoleUsageEnum.Platform, IsEnabled = true, IsDeleted = false }).ExecuteCommandAsync();
                await host.RoleMenus.GrantRoleMenuAsync(new RoleMenuRequest { Id = 84001, MenuIdList = new List<long> { Id("globalLogOperation:page"), Id("application:add") } });
                await host.UserRoles.GrantUserRoleAsync(new Service.User.Dto.UserRoleRequest { UserId = ApplicationTestHost.Member, RoleIdList = new List<long> { 84001 } });
                var accessor = new ApplicationTestHttpContextAccessor { HttpContext = ApplicationTestSession.BuildPrincipal(ApplicationTestHost.Member, false) };
                using (var services = new ServiceCollection().AddSingleton<IHttpContextAccessor>(accessor).BuildServiceProvider())
                {
                    var menus = CreateMenus(host, accessor, services);
                    accessor.HttpContext = ApplicationTestSession.BuildPrincipal(ApplicationTestHost.Outsider, false);
                    Select(accessor, applicationA);
                    Assert.Empty(await menus.GetOwnButtonPermListAsync());
                    var emptyRoutes = Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name).ToList();
                    Assert.Contains("applicationManagement", emptyRoutes);
                    Assert.Contains("systemUserCenter", emptyRoutes);
                    Assert.DoesNotContain("audit", emptyRoutes);
                    Assert.DoesNotContain("applicationMembers", emptyRoutes);
                    accessor.HttpContext = ApplicationTestSession.BuildPrincipal(ApplicationTestHost.Member, false);

                    Select(accessor, applicationA);
                    var first = await menus.GetOwnButtonPermListAsync();
                    Assert.Contains("gameMailEntity:page", first);
                    Assert.Contains("systemLogOp:page", first);
                    Assert.Contains("globalLogOperation:page", first);
                    Assert.Contains("application:add", first);
                    Assert.DoesNotContain("gamePlayerOrder:page", first);
                    var firstRoutes = Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name).ToList();
                    Assert.Contains("applicationAudit", firstRoutes);
                    Assert.Contains("globalAudit", firstRoutes);
                    var platformCatalog = Flatten(await menus.GetLoginMenuTreeAsync(RoleUsageEnum.Platform)).Select(menu => menu.Key).ToList();
                    Assert.Contains("globalLogOperation:page", platformCatalog);
                    Assert.DoesNotContain("gameMailEntity:page", platformCatalog);
                    var applicationCatalog = Flatten(await menus.GetLoginMenuTreeAsync(RoleUsageEnum.ApplicationTemplate)).Select(menu => menu.Key).ToList();
                    Assert.Contains("gameMailEntity:page", applicationCatalog);
                    Assert.DoesNotContain("gamePlayerOrder:export", applicationCatalog);
                    Assert.DoesNotContain("globalLogOperation:page", applicationCatalog);
                    Assert.DoesNotContain("applicationMembers", firstRoutes);
                    Assert.DoesNotContain("gamePlayerOrder", firstRoutes);

                    Select(accessor, applicationB);
                    var second = await menus.GetOwnButtonPermListAsync();
                    Assert.Contains("gamePlayerOrder:page", second);
                    Assert.DoesNotContain("gamePlayerOrder:export", second);
                    Assert.DoesNotContain("gameMailEntity:page", second);
                    Assert.DoesNotContain("systemLogOp:page", second);
                    var secondRoutes = Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name).ToList();
                    Assert.DoesNotContain("applicationAudit", secondRoutes);
                    Assert.Contains("globalAudit", secondRoutes);

                    await host.RevokeFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member);
                    Assert.DoesNotContain("gamePlayerOrder:page", await menus.GetOwnButtonPermListAsync());
                    var afterRevoke = Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name).ToList();
                    Assert.DoesNotContain("gamePlayerOrder", afterRevoke);
                    Assert.Contains("globalAudit", afterRevoke);
                    Select(accessor, applicationA);
                    Assert.Contains("gameMailEntity:page", await menus.GetOwnButtonPermListAsync());
                    accessor.HttpContext!.Request.Headers.Remove(ApplicationAuthorizationService.ApplicationIdHeaderName);
                    Assert.DoesNotContain("gameMailEntity:page", await menus.GetOwnButtonPermListAsync());
                    Assert.Contains("application:add", await menus.GetOwnButtonPermListAsync());
                }
            }
        }
    }

    [SkippableFact]
    public async Task SuperAdministrator_HasNoImplicitApplicationButtons_AndTemplateDisableRemovesThem()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var reason), reason);
        using (var postgres = database!)
        {
            var config = postgres.BuildDbConfig("main", true);
            config.AopEvents = new global::SqlSugar.AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var host = new ApplicationTestHost(config))
            {
                await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "menu-root");
                await host.SeedBusinessUserAsync(ApplicationTestHost.OperatorA, "menu-owner");
                host.SignIn(ApplicationTestHost.OperatorA);
                var application = await host.Applications.AddAsync(new GameFrameX.Core.Service.Application.Dto.AddApplicationRequest { Name = "OTHER", Code = "MENU_OTHER" });
                await BindAsync(host, "gamePlayerOrder:page", "api/gamePlayerOrder/page", false);
                await BindAsync(host, "gamePlayerOrder:export", "api/gamePlayerOrder/export", false);
                await BindAsync(host, "globalLogOperation:page", "api/globalLogOperation/page", true);
                await BindAsync(host, "gamePaymentConfigEntity:page", "api/gamePaymentConfig/page", false);
                await BindAsync(host, "gamePenalty:page", "api/gamePenalty/page", false);
                var accessor = new ApplicationTestHttpContextAccessor { HttpContext = ApplicationTestSession.BuildPrincipal(ApplicationTestHost.SuperAdministrator, true) };
                using (var services = new ServiceCollection().AddSingleton<IHttpContextAccessor>(accessor).BuildServiceProvider())
                {
                    var menus = CreateMenus(host, accessor, services);
                    Select(accessor, application.Id);
                    Assert.DoesNotContain("gamePlayerOrder:page", await menus.GetOwnButtonPermListAsync());
                    Assert.Contains("globalLogOperation:page", await menus.GetOwnButtonPermListAsync());
                    Assert.DoesNotContain("gamePaymentConfigEntity:copyNotifyUrl", await menus.GetOwnButtonPermListAsync());
                    Assert.DoesNotContain("penaltyEnforcement", Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name));
                    var reader = await host.SeedTemplateRoleAsync("menu_root_reader", Id("gamePlayerOrder:page"), Id("gamePaymentConfigEntity:page"));
                    await host.GrantFromAdministratorAsync(ApplicationTestHost.OperatorA, application.Id, ApplicationTestHost.SuperAdministrator, reader);
                    Assert.Contains("gamePlayerOrder:page", await menus.GetOwnButtonPermListAsync());
                    Assert.Contains("gamePaymentConfigEntity:page", await menus.GetOwnButtonPermListAsync());
                    Assert.DoesNotContain("gamePaymentConfigEntity:copyNotifyUrl", await menus.GetOwnButtonPermListAsync());
                    Assert.DoesNotContain("gamePlayerOrder:export", await menus.GetOwnButtonPermListAsync());
                    Assert.DoesNotContain("applicationMember:grant", await menus.GetOwnButtonPermListAsync());
                    await host.Db.Updateable<RoleEntity>().SetColumns(role => role.IsEnabled == false).Where(role => role.Id == reader).ExecuteCommandAsync();
                    Assert.DoesNotContain("gamePlayerOrder:page", await menus.GetOwnButtonPermListAsync());
                    accessor.HttpContext = ApplicationTestSession.BuildPrincipal(ApplicationTestHost.OperatorA, false);
                    Select(accessor, application.Id);
                    Assert.Contains("gamePaymentConfigEntity:copyNotifyUrl", await menus.GetOwnButtonPermListAsync());
                    Assert.Contains("penaltyEnforcement", Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name));
                    Assert.Contains("applicationMember:grant", await menus.GetOwnButtonPermListAsync());
                    Assert.Contains("applicationMembers", Flatten(await menus.GetLoginMenuTreeAsync()).Select(menu => menu.Name));
                }
            }
        }
    }

    private static GlobalMenuService CreateMenus(ApplicationTestHost host, IHttpContextAccessor accessor, IServiceProvider services)
    {
        return new GlobalMenuService(new CurrentUserContext(accessor), new SqlSugarRepository<GlobalMenuEntity>(host.Db),
            new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions())), services, host.Db);
    }

    private static async Task BindAsync(ApplicationTestHost host, string key, string route, bool platform)
    {
        // 菜单来自正式种子，绑定使用与真实目录相同的稳定动作身份。
        Assert.True(await host.Db.Queryable<GlobalMenuEntity>().AnyAsync(menu => menu.Id == Id(key)));
        await host.SeedEndpointAsync("POST", route, platform, Id(key));
    }

    private static long Id(string key)
    {
        return StableSeedId.Menu(key);
    }

    private static void Select(IHttpContextAccessor accessor, long applicationId)
    {
        accessor.HttpContext!.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = applicationId.ToString();
    }

    private static IEnumerable<MenuResponse> Flatten(IEnumerable<MenuResponse> menus)
    {
        foreach (var menu in menus)
        {
            yield return menu;
            if (menu.Children == null)
            {
                continue;
            }

            foreach (var child in Flatten(menu.Children))
            {
                yield return child;
            }
        }
    }
}