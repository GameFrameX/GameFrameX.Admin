using GameFrameX.Application.ClientDelivery.LoginTicket.GameLoginTicketKey;
using GameFrameX.Application.CommerceCenter.GameRedeemCodeUseRecord;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder;
using GameFrameX.Application.Platform.DataBase;
using GameFrameX.Application.Platform.Dictionary;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Menu;
using System.Reflection;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Tests.Architecture;
using GameFrameX.Web.Api.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using GameFrameX.Web.Api.Handlers;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class ApiEndpointCatalogSyncTests
{
    [Fact]
    public void Catalog_UsesMvcDeclarationsWithoutBusinessRouteLiterals()
    {
        var source = File.ReadAllText(FindSourceFile(nameof(ApiEndpointCatalogSync)).FullName);
        Assert.DoesNotContain("\"api/", source, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SelectionPermissions_PreferPairedButtonThenPageWhenAvailable()
    {
        foreach (var group in AdminEndpointGoldenSnapshotTests.Actions.Value.GroupBy(action => action.ControllerTypeInfo))
        {
            var controller = group.ToArray();
            var selectors = controller.Where(action => action.ActionName is nameof(CrudActionRoutes.Select)
                or nameof(CrudActionRoutes.SelectString)).ToArray();
            foreach (var action in selectors)
            {
                Assert.True(action.MethodInfo.IsDefined(typeof(SelectionPermissionAttribute)), action.DisplayName);
                var expected = selectors.Where(candidate => candidate != action)
                    .Concat(controller.Where(candidate => candidate.ActionName == nameof(CrudActionRoutes.Page)));
                Assert.Equal(expected, AdminApiEndpointMetadata.GetPermissionSources(action, controller));
            }
        }
    }

    [Theory]
    [InlineData(typeof(GameRedeemCodeUseRecordController), nameof(GameRedeemCodeUseRecordController.GameAreaEntityAreaIdDropdownAsync), nameof(GameRedeemCodeUseRecordController.PageAsync))]
    [InlineData(typeof(GlobalDictionaryTypeController), nameof(GlobalDictionaryTypeController.ListAsync), nameof(GlobalDictionaryTypeController.PageAsync))]
    [InlineData(typeof(GlobalDictionaryDataController), nameof(GlobalDictionaryDataController.ListAsync), nameof(GlobalDictionaryDataController.PageAsync))]
    [InlineData(typeof(GlobalMenuController), nameof(GlobalMenuController.EndpointPermissionMapAsync), nameof(GlobalMenuController.ListAsync))]
    [InlineData(typeof(SystemConfigController), nameof(SystemConfigController.ListAsync), nameof(SystemConfigController.PageAsync))]
    [InlineData(typeof(SystemConfigController), nameof(SystemConfigController.GroupListAsync), nameof(SystemConfigController.PageAsync))]
    [InlineData(typeof(SystemDatabaseController), nameof(SystemDatabaseController.ColumnList), nameof(SystemDatabaseController.List))]
    [InlineData(typeof(SystemDatabaseController), nameof(SystemDatabaseController.TableList), nameof(SystemDatabaseController.List))]
    [InlineData(typeof(SystemDatabaseController), nameof(SystemDatabaseController.DbTypeList), nameof(SystemDatabaseController.List))]
    [InlineData(typeof(GameWebShopOrderController), nameof(GameWebShopOrderController.AddAsync), null)]
    [InlineData(typeof(GameUserController), nameof(GameUserController.UpdateAsync), null)]
    [InlineData(typeof(GameLoginTicketKeyController), nameof(GameLoginTicketKeyController.DeleteAsync), null)]
    public void BusinessActions_ResolveExpectedExplicitPermission(Type type, string method, string? owner)
    {
        var controller = AdminEndpointGoldenSnapshotTests.Actions.Value
            .Where(action => action.ControllerTypeInfo.AsType() == type).ToArray();
        var action = Assert.Single(controller, candidate => candidate.MethodInfo.Name == method);
        var sources = AdminApiEndpointMetadata.GetPermissionSources(action, controller);
        if (owner == null)
        {
            Assert.True(action.MethodInfo.IsDefined(typeof(DisableAutomaticPermissionBindingAttribute)));
            Assert.Empty(sources);
        }
        else
        {
            Assert.Equal(owner, Assert.Single(sources).MethodInfo.Name);
        }
    }

    [Theory]
    [InlineData(nameof(Missing))]
    [InlineData(nameof(Conflicting))]
    [InlineData(nameof(Circular))]
    [InlineData(nameof(CrossScope))]
    public void InvalidPermissionSources_FailClosed(string name)
    {
        var actions = new[] { nameof(Missing), nameof(Conflicting), nameof(Circular), nameof(CrossScope), nameof(Platform) }
            .Select(method => new ControllerActionDescriptor
            {
                ControllerTypeInfo = GetType().GetTypeInfo(),
                MethodInfo = GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!
            }).ToArray();
        var action = actions.Single(candidate => candidate.MethodInfo.Name == name);
        Assert.Throws<InvalidOperationException>(() => AdminApiEndpointMetadata.GetPermissionSources(action, actions));
    }

    [UsePermissionOf(nameof(object.GetType))]
    private static void Missing() { }

    [UsePermissionOf(nameof(Platform)), DisableAutomaticPermissionBinding]
    private static void Conflicting() { }

    [UsePermissionOf(nameof(Circular))]
    private static void Circular() { }

    [UsePermissionOf(nameof(Platform))]
    private static void CrossScope() { }

    [PlatformScoped]
    private static void Platform() { }

    [Fact]
    public void StartAsync_ReloadsMenuSeedCatalogAfterEndpointSyncBeforeCacheWarmup()
    {
        var sourceFile = FindSourceFile(nameof(ApiEndpointCatalogSync));
        var source = File.ReadAllText(sourceFile.FullName);
        var reloadCatalog = source.IndexOf("MenuSeedCatalog.LoadFromDb(menuRepository.Context);", StringComparison.Ordinal);
        var warmCache = source.IndexOf("await WarmEndpointPermissionCacheAsync(endpointRepository, bindingRepository, cache);", StringComparison.Ordinal);

        Assert.True(reloadCatalog >= 0);
        Assert.True(warmCache >= 0);
        Assert.True(reloadCatalog < warmCache);
    }

    [Fact]
    public void BindingMigration_CoversParameterizedRouteNames()
    {
        var sourceFile = FindSourceFile(nameof(ApiEndpointCatalogSync));
        var source = File.ReadAllText(sourceFile.FullName);

        Assert.Contains("routePath + \"/{\"", source, StringComparison.Ordinal);
        Assert.Contains("StartsWith(parameterizedPrefix", source, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupSync_DoesNotRewriteRoleMenuGrants()
    {
        var sourceFile = FindSourceFile(nameof(ApiEndpointCatalogSync));
        var source = File.ReadAllText(sourceFile.FullName);

        Assert.DoesNotContain("RoleMenuEntity", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SyncDefaultRoleMenusAsync", source, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildRoleMenus", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ReconcileEndpoints_ClearsQueryFilterAndRevivesSoftDeletedRows()
    {
        var sourceFile = FindSourceFile(nameof(ApiEndpointCatalogSync));
        var source = File.ReadAllText(sourceFile.FullName);

        // 对账必须临时清除查询过滤器（ISafeDeletedFilter/ISafeEnabledFilter）：否则活端点匹配不到
        // 被软删除/禁用的同键物理行 → 走插入分支 → 撞全表唯一约束 ux_global_api_endpoint_method_route，
        // 事务回滚导致启动 fail-fast。repository.Context 前缀限定到对账方法本身（menuRepository/bindingRepository 另有清过滤器）。
        Assert.Contains("repository.Context.QueryFilter.ClearAndBackup()", source, StringComparison.Ordinal);
        Assert.Contains("repository.Context.QueryFilter.Restore()", source, StringComparison.Ordinal);

        // 匹配到软删除行必须复活：否则运行期缓存查询（带过滤器）仍看不到该端点，授权漏口。
        Assert.Contains("if (row.IsDeleted == true)", source, StringComparison.Ordinal);
        Assert.Contains("row.IsDeleted = false;", source, StringComparison.Ordinal);
    }

    private static FileInfo FindSourceFile(string typeName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var candidates = Directory.EnumerateFiles(directory.FullName, typeName + ".cs", SearchOption.AllDirectories)
                .Where(u => !u.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Where(u => !u.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Select(u => new FileInfo(u))
                .ToArray();
            if (candidates.Length == 1)
            {
                return candidates[0];
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"找不到 {typeName}.cs。");
    }
}