using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Business;
using GameFrameX.Core.Tests.SqlSugar;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.System;

/// <summary>使用独占 PostgreSQL 数据库验证菜单种子清理与授权隔离。</summary>
[Collection("MenuSeedCatalog")]
public class MenuSeedStaleRowCleanerTests
{
    public MenuSeedStaleRowCleanerTests()
    {
        SqlSugarCache.Configure(new FakeCache());
    }

    [Fact]
    public void Clean_SoftDeletesStaleAndRetiredAutomaticRows_KeepsSeed()
    {
        var db = CreateClient(out var database);
        try
        {
            var parentRoute = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("route:demo"),
                Key = "route:demo",
                Pid = 0,
                Type = MenuTypeEnum.Menu,
                Title = "演示页面"
            });
            var seedButton = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("demoEntity:page"),
                Key = "demoEntity:page",
                Pid = parentRoute.Id,
                Type = MenuTypeEnum.Button,
                Permission = "demoEntity:page",
                Title = "查询"
            });
            var staleButton = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("demoOldEntity:page"),
                Key = "demoOldEntity:page",
                Pid = parentRoute.Id,
                Type = MenuTypeEnum.Button,
                Permission = "demoEntity:page",
                Title = "查询(旧)"
            });
            var autoButton = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("permission:auto:demo:page"),
                Key = "permission:auto:demo:page",
                Pid = staleButton.Id,
                Type = MenuTypeEnum.Button,
                Title = "自动权限:api/demo/page"
            });
            db.Insertable(new List<GlobalMenuEntity> { parentRoute, seedButton, staleButton, autoButton }).ExecuteCommand();

            var seedIdsByKey = new Dictionary<string, long>(StringComparer.Ordinal)
            {
                { "route:demo", StableSeedId.Menu("route:demo") },
                { "demoEntity:page", StableSeedId.Menu("demoEntity:page") }
            };

            var removedKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);

            Assert.Equal(new[] { "demoOldEntity:page", "permission:auto:demo:page" }, removedKeys);

            var rows = db.Queryable<GlobalMenuEntity>().ToList();
            Assert.True(rows.Single(u => u.Key == "demoOldEntity:page").IsDeleted);
            Assert.False(rows.Single(u => u.Key == "route:demo").IsDeleted);
            Assert.False(rows.Single(u => u.Key == "demoEntity:page").IsDeleted);
            var auto = rows.Single(u => u.Key == "permission:auto:demo:page");
            Assert.True(auto.IsDeleted);

            // 幂等：残留已软删后再次清理不再命中任何行
            var secondRunKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);
            Assert.Empty(secondRunKeys);
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Fact]
    public void Clean_PureSeedDatabase_RemovesNothing()
    {
        var db = CreateClient(out var database);
        try
        {
            var seedRows = GlobalMenuSeedData.BuildData().Select(Normalize).ToList();
            db.Insertable(seedRows).ExecuteCommand();
            var seedIdsByKey = BuildSeedIdsByKey(seedRows);

            var removedKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);

            Assert.Empty(removedKeys);
            Assert.Equal(seedRows.Count, db.Queryable<GlobalMenuEntity>().Where(u => u.IsDeleted == false).Count());
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Fact]
    public void Clean_ThenLoadFromDb_HealsLegacyDuplicatePermissionRows_GFX741()
    {
        var db = CreateClient(out var database);
        try
        {
            var seedRows = GlobalMenuSeedData.BuildData().Select(Normalize).ToList();
            db.Insertable(seedRows).ExecuteCommand();
            var seedIdsByKey = BuildSeedIdsByKey(seedRows);

            // 复活 脏数据形态：旧简写 Key 子树（1 route + 1 按钮样本）与新全称 Key 行同 Permission 并存
            var legacyRoute = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("route:adCallbackConfigEntity"),
                Key = "route:adCallbackConfigEntity",
                Pid = 0,
                Type = MenuTypeEnum.Menu,
                Title = "广告回调配置(旧)"
            });
            var legacyPage = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu("adCallbackConfigEntity:page"),
                Key = "adCallbackConfigEntity:page",
                Pid = legacyRoute.Id,
                Type = MenuTypeEnum.Button,
                Permission = "advertisementCallbackConfig:page",
                Title = "查询(旧)"
            });
            db.Insertable(new List<GlobalMenuEntity> { legacyRoute, legacyPage }).ExecuteCommand();

            // 修复前：ValidateDbMenus 因 Permission 重复拒绝加载
            var before = Assert.Throws<InvalidOperationException>(() => MenuSeedCatalog.LoadFromDb(db));
            Assert.Contains("global_menu.Permission 重复: advertisementCallbackConfig:page", before.Message);

            var removedKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);
            Assert.Equal(new[] { "adCallbackConfigEntity:page", "route:adCallbackConfigEntity" }, removedKeys.OrderBy(u => u, StringComparer.Ordinal).ToArray());

            // 清理后加载通过，且该 Permission 只剩一条有效定义（种子全称 Key 行）
            MenuSeedCatalog.LoadFromDb(db);
            var permissionRows = MenuSeedCatalog.AllDefinitions
                .Where(u => u.Permission == "advertisementCallbackConfig:page")
                .ToList();
            var row = Assert.Single(permissionRows);
            Assert.Equal("advertisementCallbackConfig:page", row.Key);
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Fact]
    public void Clean_ThenLoadFromDb_HealsDuplicateSeedKeyWrongIdRows_IdDrift()
    {
        var db = CreateClient(out var database);
        try
        {
            var seedRows = GlobalMenuSeedData.BuildData().Select(Normalize).ToList();
            db.Insertable(seedRows).ExecuteCommand();
            var seedIdsByKey = BuildSeedIdsByKey(seedRows);

            // 复现 Id 漂移脏数据形态：route:dashboard 存在旧 19 位雪花 Id 行（StableSeedId 紧凑布局切换前残留），
            // 与种子权威 Id 行同 Key 并存 → ValidateDbMenus 因「global_menu.Key 重复」拒绝加载
            var legacyDashboard = Normalize(new GlobalMenuEntity
            {
                Id = 2040657799165320518,
                Key = "route:dashboard",
                Pid = 0,
                Type = MenuTypeEnum.Dir,
                Name = "dashboard",
                Title = "工作台(旧)"
            });
            db.Insertable(legacyDashboard).ExecuteCommand();

            var before = Assert.Throws<InvalidOperationException>(() => MenuSeedCatalog.LoadFromDb(db));
            Assert.Contains("global_menu.Key 重复: route:dashboard", before.Message);
            Assert.Contains("2040657799165320518/route:dashboard", before.Message);
            Assert.Contains("34586757242182/route:dashboard", before.Message);

            var removedKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);
            Assert.Equal(new[] { "route:dashboard" }, removedKeys);

            // 清理后加载通过，route:dashboard 只剩种子权威 Id 行
            MenuSeedCatalog.LoadFromDb(db);
            var dashboard = MenuSeedCatalog.Menus.Single(u => u.Key == "route:dashboard");
            Assert.Equal(StableSeedId.Menu("route:dashboard"), dashboard.Id);
            Assert.Equal((long)34586757242182, dashboard.Id);
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Fact]
    public void Clean_WrongIdRowWithoutAuthoritativeRow_IsKept()
    {
        var db = CreateClient(out var database);
        try
        {
            // 权威行缺席（如本次启动未执行 upsert）时，同 Key 异 Id 行是该 Key 唯一有效定义，不得误删
            var soleRow = Normalize(new GlobalMenuEntity
            {
                Id = 2040657799165320518,
                Key = "route:demo",
                Pid = 0,
                Type = MenuTypeEnum.Menu,
                Title = "演示页面"
            });
            db.Insertable(soleRow).ExecuteCommand();
            var seedIdsByKey = new Dictionary<string, long>(StringComparer.Ordinal)
            {
                { "route:demo", StableSeedId.Menu("route:demo") }
            };

            var removedKeys = MenuSeedStaleRowCleaner.RemoveStaleRows(db, seedIdsByKey);

            Assert.Empty(removedKeys);
            Assert.False(db.Queryable<GlobalMenuEntity>().Single(u => u.Key == "route:demo").IsDeleted);
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Fact]
    public void LoadFromDb_DuplicatePermissionError_ListsConflictingRowIdsAndKeys()
    {
        var db = CreateClient(out var database);
        try
        {
            var first = Normalize(new GlobalMenuEntity
            {
                Id = 111,
                Key = "demoEntity:page",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "demoEntity:page",
                Title = "查询"
            });
            var second = Normalize(new GlobalMenuEntity
            {
                Id = 222,
                Key = "demoOldEntity:page",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "demoEntity:page",
                Title = "查询(旧)"
            });
            db.Insertable(new List<GlobalMenuEntity> { first, second }).ExecuteCommand();

            var error = Assert.Throws<InvalidOperationException>(() => MenuSeedCatalog.LoadFromDb(db));

            Assert.Contains("111/demoEntity:page", error.Message);
            Assert.Contains("222/demoOldEntity:page", error.Message);
        }
        finally
        {
            DisposeClient(db, database);
        }
    }

    [Theory]
    [InlineData("page")]
    [InlineData("add")]
    public void RetiredButtons_DoNotTransferGrantsEvenWhenPermissionsMatch(string operation)
    {
        using (var database = PostgresTestDatabase.CreateRequired())
        using (var client = new SqlSugarClient(database.BuildDbConfig("main", false)))
        {
            client.CodeFirst.InitTables<GlobalMenuEntity, RoleMenuEntity>();
            var currentKey = "gamePenalty:" + operation;
            var previousKey = "gamePenaltyEntity:" + operation;
            var current = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu(currentKey), Key = currentKey,
                Type = MenuTypeEnum.Button, Permission = "gamePenalty." + operation, Title = "处罚"
            });
            var previous = Normalize(new GlobalMenuEntity
            {
                Id = StableSeedId.Menu(previousKey), Key = previousKey,
                Type = MenuTypeEnum.Button, Permission = current.Permission, Title = "处罚"
            });
            client.Insertable(new[] { previous, current }).ExecuteCommand();
            client.Insertable(new RoleMenuEntity { Id = 1, RoleId = 99, MenuId = previous.Id }).ExecuteCommand();
            var seeds = BuildSeedIdsByKey(new[] { current });
            Assert.Single(MenuSeedStaleRowCleaner.RemoveStaleRows(client, seeds));
            Assert.Empty(MenuSeedStaleRowCleaner.RemoveStaleRows(client, seeds));
            var grant = Assert.Single(client.Queryable<RoleMenuEntity>().ToList());
            Assert.Equal(99, grant.RoleId);
            Assert.Equal(previous.Id, grant.MenuId);
        }
    }

    private static SqlSugarClient CreateClient(out PostgresTestDatabase database)
    {
        database = PostgresTestDatabase.CreateRequired();
        var client = new SqlSugarClient(database.BuildDbConfig("main", false));
        client.CodeFirst.InitTables<GlobalMenuEntity>();
        return client;
    }

    private static GlobalMenuEntity Normalize(GlobalMenuEntity source)
    {
        return new GlobalMenuEntity
        {
            Id = source.Id,
            Pid = source.Pid,
            Type = source.Type,
            Key = source.Key ?? string.Empty,
            Name = source.Name ?? string.Empty,
            Path = source.Path ?? string.Empty,
            Component = source.Component ?? string.Empty,
            Redirect = source.Redirect ?? string.Empty,
            Permission = source.Permission ?? string.Empty,
            Title = source.Title,
            TitleCode = source.TitleCode ?? string.Empty,
            Icon = source.Icon ?? string.Empty,
            IsIframe = source.IsIframe,
            OutLink = source.OutLink ?? string.Empty,
            IsHide = source.IsHide,
            IsKeepAlive = source.IsKeepAlive,
            IsAffix = source.IsAffix,
            OrderNo = source.OrderNo,
            Remark = source.Remark ?? string.Empty,
            SuperAdminOnly = source.SuperAdminOnly,
            AllowAdminWhenSuperAdminOnly = source.AllowAdminWhenSuperAdminOnly,
            IsEnabled = source.IsEnabled ?? true,
            IsDeleted = false,
            CreatedId = 0,
            CreatedName = "test",
            CreatedTime = source.CreatedTime,
            UpdatedId = 0,
            UpdatedName = "test",
            UpdateTime = source.UpdateTime ?? source.CreatedTime,
            UpdateCount = 0,
            DeletedId = 0,
            DeletedName = string.Empty,
            DeleteTime = 0
        };
    }


    /// <summary>
    /// 构建种子 Key → 权威 Id 映射（同 SqlSugarSetup 主库清理入参的构建口径：Key 非空、重复 Key 取首行）。
    /// </summary>
    private static Dictionary<string, long> BuildSeedIdsByKey(IReadOnlyList<GlobalMenuEntity> seedRows)
    {
        return seedRows
            .Where(u => !string.IsNullOrWhiteSpace(u.Key))
            .GroupBy(u => u.Key!, StringComparer.Ordinal)
            .ToDictionary(u => u.Key, u => u.First().Id, StringComparer.Ordinal);
    }

    private static void DisposeClient(SqlSugarClient client, PostgresTestDatabase database)
    {
        client.Dispose();
        database.Dispose();
    }
}
