using GameFrameX.Core.Cache;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
/// 真实 PostgreSQL 旧平台菜单基线回归：维护只读报告缺列，实施回滚，普通启动不自动推断权限元数据。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class CodeFirstSchemaEvolutionPostgresTests
{
    private const long LegacyMenuId = 990001;

    public CodeFirstSchemaEvolutionPostgresTests()
    {
        // 种子与初始化链路会触碰静态运行期缓存，先就位测试替身
        SqlSugarCache.Configure(new FakeCache());
    }

    /// <summary>缺失菜单权限列必须逐列诊断，模拟、实施和校验均不能改动既有菜单或业务归属。</summary>
    [SkippableTheory]
    [InlineData("simulate", false)]
    [InlineData("apply", false)]
    [InlineData("verify", false)]
    [InlineData("simulate", true)]
    [InlineData("apply", true)]
    [InlineData("verify", true)]
    public void Maintenance_OnLegacyGlobalMenuWithoutSeedColumns_ReportsDifferencesWithoutMutation(string mode, bool completed)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var unavailableReason), unavailableReason);
        using (postgres)
        { using (var scope = CreateScope(postgres, out var config))
        {
            var mainDatabase = scope.GetConnectionScope("main");
            SqlSugarSetup.InitDatabase(scope, config, new[] { typeof(GlobalMenuEntity), typeof(SystemUserEntity) });
            mainDatabase.Insertable(BuildLegacyMenu()).ExecuteCommand();
            mainDatabase.Ado.ExecuteCommand("ALTER TABLE global_menu_entity DROP COLUMN super_admin_only");
            mainDatabase.Ado.ExecuteCommand("ALTER TABLE global_menu_entity DROP COLUMN allow_admin_when_super_admin_only");
            if (!completed)
                { mainDatabase.Ado.ExecuteCommand("DROP TABLE system_ownership_migration_entity"); }
            string Snapshot() => mainDatabase.Ado.GetString("SELECT row_to_json(menu)::text FROM global_menu_entity menu WHERE id=990001")
                + string.Join(",", mainDatabase.Ado.SqlQuery<string>("SELECT column_name FROM information_schema.columns WHERE table_schema=current_schema() AND table_name='global_menu_entity' ORDER BY ordinal_position"));

            var before = Snapshot();

            var startup = Assert.Throws<InvalidOperationException>(() =>
                SqlSugarSetup.InitDatabase(scope, config, new[] { typeof(GlobalMenuEntity), typeof(SystemUserEntity) }));
            Assert.Contains("维护入口", startup.Message);
            using (var maintenance = GameFrameX.Core.SqlSugar.OwnershipMigration.OwnershipMigrationDatabaseGate.Open(config))
            {
                var coordinator = new GameFrameX.Application.OwnershipMigration.OwnershipMigrationCoordinator(
                    new GameFrameX.Core.SqlSugar.OwnershipMigration.OwnershipMigrationSchema(),
                    new GameFrameX.Application.OwnershipMigration.Data.OwnershipDataMigration(),
                    new GameFrameX.Application.OwnershipMigration.Grants.OwnershipGrantMigration());
                var report = coordinator.Run(maintenance, mode, 71, mode == "apply", mode == "apply" ? "test-backup" : "");
                Assert.False(report.CanSwitch);
                Assert.False(report.Committed);
                Assert.Equal(completed ? "fresh-completed" : "legacy", report.Classification);
                Assert.Equal(new[] { "allow_admin_when_super_admin_only", "super_admin_only" },
                    report.Result.Differences.OrderBy(item => item.Key).Select(item => item.Key));
                Assert.All(report.Result.Differences, item =>
                {
                    Assert.True(item.Blocking);
                    Assert.Equal("global_menu_entity", item.Table);
                    Assert.Equal("PLATFORM_COLUMN_MISSING", item.Code);
                });
                Assert.Equal(before, Snapshot());
                Assert.Equal(0, mainDatabase.Ado.GetInt("SELECT COUNT(*) FROM application_entity"));
                Assert.Equal(completed, mainDatabase.DbMaintenance.IsAnyTable("system_ownership_migration_entity", false));

            }
        } }
    }


    private static GlobalMenuEntity BuildLegacyMenu()
    {
        return new GlobalMenuEntity
        {
            Id = LegacyMenuId,
            Pid = 0,
            Key = "legacy:menu",
            Title = "legacy",
            TitleCode = "legacy",
            Name = "legacy",
            Path = "/legacy",
            Type = MenuTypeEnum.Dir,
            OrderNo = 9999,
            Icon = string.Empty,
            IsEnabled = true,
            IsDeleted = false,
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
    }

    private static SqlSugarScope CreateScope(PostgresTestDatabase postgres, out DbConnectionConfig config)
    {
        // BuildDbConfig 已走 SqlSugarSetup.SetDbConfig 装配列名映射等外部服务（snake_case），与生产同链路
        config = postgres.BuildDbConfig("main", enableSeed: false);
        return new SqlSugarScope(new List<ConnectionConfig> { config, });
    }
}
