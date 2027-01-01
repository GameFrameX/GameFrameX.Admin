using GameFrameX.Core.Cache;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Config.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.System;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
/// 系统参数分页走统一排序：默认按创建时间降序并以主键作次序键；请求的排序字段不是输出类型属性名时回退默认，且 SQL 中不出现请求原文。
/// </summary>
public sealed class SystemConfigPageOrderingTests
{
    [SkippableFact]
    public async Task Page_WithoutOrderBy_ReturnsNewestFirst_ThenByIdDescending()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var owned, out var reason), reason);
        using (owned)
        {
            using var db = OpenReadyDatabase(owned!);
            InsertConfig(db, 1, 300, "cfg-newest");
            InsertConfig(db, 2, 100, "cfg-oldest");
            InsertConfig(db, 3, 200, "cfg-tie-b");
            InsertConfig(db, 4, 200, "cfg-tie-a");
            var service = BuildService(db);

            var page = await service.PageAsync(new PageConfigRequest { Page = 1, PageSize = 20 });

            Assert.Equal(new[] { "cfg-newest", "cfg-tie-a", "cfg-tie-b", "cfg-oldest" }, page.Items.Select(item => item.Code).ToArray());
        }
    }

    [SkippableTheory]
    [InlineData("1; --", false)]
    [InlineData("(SELECT CASE WHEN (1 = 1) THEN 1 ELSE 2 END)", false)]
    [InlineData("No_Such_Column", false)]
    [InlineData("Value'", true)]
    [InlineData("Value //", true)]
    public async Task Page_WithUnknownOrderBy_FallsBackToDefault_WithoutEchoingInput(string orderBy, bool descending)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var owned, out var reason), reason);
        using (owned)
        {
            using var db = OpenReadyDatabase(owned!);
            InsertConfig(db, 1, 300, "cfg-newest");
            InsertConfig(db, 2, 100, "cfg-oldest");
            var statements = new List<string>();
            db.Aop.OnLogExecuting = (sql, _) => statements.Add(sql);
            var service = BuildService(db);

            var page = await service.PageAsync(new PageConfigRequest { Page = 1, PageSize = 20, OrderBy = orderBy, IsDescending = descending });

            Assert.Equal(new[] { "cfg-newest", "cfg-oldest" }, page.Items.Select(item => item.Code).ToArray());
            var pageStatement = Assert.Single(statements, sql => sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("ORDER BY \"createdtime\" DESC,\"id\" DESC", pageStatement, StringComparison.Ordinal);
            Assert.DoesNotContain("CASE WHEN", pageStatement, StringComparison.Ordinal);
            Assert.DoesNotContain("No_Such_Column", pageStatement, StringComparison.Ordinal);
            Assert.DoesNotContain("Value", pageStatement, StringComparison.Ordinal);
        }
    }

    [SkippableFact]
    public async Task Page_EveryResponseProperty_IsSortableInBothDirections()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var owned, out var reason), reason);
        using (owned)
        {
            using var db = OpenReadyDatabase(owned!);
            InsertConfig(db, 1, 300, "cfg-newest");
            InsertConfig(db, 2, 100, "cfg-oldest");
            var service = BuildService(db);

            // 白名单按输出类型属性名放行，每个属性都必须对应投影里真实存在的列，否则会生成列不存在的 SQL
            foreach (var property in typeof(SystemConfigResponse).GetProperties())
            {
                foreach (var descending in new[] { false, true })
                {
                    var page = await service.PageAsync(new PageConfigRequest { Page = 1, PageSize = 20, OrderBy = property.Name, IsDescending = descending });
                    Assert.Equal(2, page.Total);
                }
            }
        }
    }

    [SkippableFact]
    public async Task Page_WithKnownOrderBy_SortsByRequestedProperty()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var owned, out var reason), reason);
        using (owned)
        {
            using var db = OpenReadyDatabase(owned!);
            InsertConfig(db, 1, 300, "cfg-c");
            InsertConfig(db, 2, 100, "cfg-a");
            InsertConfig(db, 3, 200, "cfg-b");
            var service = BuildService(db);

            var page = await service.PageAsync(new PageConfigRequest { Page = 1, PageSize = 20, OrderBy = "code", IsDescending = false });

            Assert.Equal(new[] { "cfg-a", "cfg-b", "cfg-c" }, page.Items.Select(item => item.Code).ToArray());
        }
    }

    private static SqlSugarClient OpenReadyDatabase(PostgresTestDatabase owned)
    {
        var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = owned.ConnectionString };
        MainDatabaseInitializer.EnsureReady(config);
        return MainDatabaseInitializer.OpenMaintenanceConnection(config);
    }

    private static void InsertConfig(ISqlSugarClient db, long id, long createdTime, string code)
    {
        var row = new SystemConfigEntity
        {
            Id = id,
            CreatedTime = createdTime,
            Name = code,
            Code = code,
            Value = "1",
            GroupCode = "ordering-test"
        };
        foreach (var property in row.GetType().GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite && property.GetValue(row) == null))
        {
            property.SetValue(row, string.Empty);
        }

        db.Insertable(row).ExecuteCommand();
    }

    private static SystemConfigService BuildService(ISqlSugarClient db)
    {
        var repository = new SqlSugarRepository<SystemConfigEntity> { Context = db };
        var cache = new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions()));
        return new SystemConfigService(repository, cache);
    }
}