using GameFrameX.Core.Service.Config.Dto;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.NoticeCenter.GameAnnouncement.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class PageOrderingTests
{
    [Theory]
    [InlineData("name")]
    [InlineData("NAME")]
    [InlineData("Name")]
    public void ResolvePageOrder_MatchesPropertyIgnoringCase_AndKeepsRequestedDirection(string orderBy)
    {
        var order = PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), orderBy, descending: false);

        Assert.Equal(nameof(PageOrderingRow.Name), order.Field.Name);
        Assert.False(order.Descending);
        Assert.Equal(nameof(PageOrderingRow.Id), order.TieBreaker?.Name);
    }

    [Fact]
    public void ResolvePageOrder_AppliesDescendingDirection()
    {
        var order = PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), "Name", descending: true);

        Assert.True(order.Descending);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NotAProperty")]
    public void ResolvePageOrder_FallsBackToDefaultDescending_WhenFieldIsMissing(string? orderBy)
    {
        var order = PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), orderBy, descending: false);

        Assert.Equal(nameof(PageOrderingRow.CreatedTime), order.Field.Name);
        Assert.True(order.Descending);
        Assert.Equal(nameof(PageOrderingRow.Id), order.TieBreaker?.Name);
    }

    [Theory]
    [InlineData("Name; DROP TABLE sys_config")]
    [InlineData("1 --")]
    [InlineData("Name'")]
    [InlineData("Name //")]
    [InlineData("(SELECT CASE WHEN (1 = 1) THEN 1 ELSE 2 END)")]
    [InlineData("Name DESC, (SELECT 1)")]
    [InlineData("Name; --")]
    [InlineData("createdTime DESC, (SELECT CASE WHEN (1 = 1) THEN 1 ELSE 2 END) --")]
    public void ResolvePageOrder_NeverMatchesCallerText(string orderBy)
    {
        // 请求值只用于查属性索引，不可能成为排序字段；未命中即回退默认
        var order = PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), orderBy, descending: false);

        Assert.Equal(nameof(PageOrderingRow.CreatedTime), order.Field.Name);
    }

    [Fact]
    public void ResolvePageOrder_OmitsTieBreaker_WhenSortingById()
    {
        Assert.Null(PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), "Id", descending: true).TieBreaker);
        var ascending = PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), "id", descending: false);
        Assert.Equal(nameof(PageOrderingRow.Id), ascending.Field.Name);
        Assert.False(ascending.Descending);
        Assert.Null(ascending.TieBreaker);
    }

    [Fact]
    public void ResolvePageOrder_OmitsTieBreaker_WhenOutputHasNoId()
    {
        var order = PageOrdering.ResolvePageOrder(typeof(PageOrderingNoIdRow), null, descending: false, defaultField: "Label");

        Assert.Equal("Label", order.Field.Name);
        Assert.Null(order.TieBreaker);
    }

    [Fact]
    public void ResolvePageOrder_Throws_WhenDefaultFieldIsNotAProperty()
    {
        Assert.Throws<ArgumentException>(() => PageOrdering.ResolvePageOrder(typeof(PageOrderingRow), null, descending: false, defaultField: "Missing"));
    }

    [Fact]
    public void ApplyPageOrder_EmitsOrderByOnProjectionAliases_ForPostgreSQL()
    {
        using var db = OpenConfiguredClient();
        // 复现生产热态：首次物化投影 DTO 时 SqlSugar 会把「属性名 ≠ 列名」的列注册进客户端映射表，之后的 lambda 解析都查这张表；
        // 投影 DTO 的列名就是属性名，不应有任何注册项，否则 MergeTable 后的排序会引用不存在的下划线列
        db.InitMappingInfo(typeof(SystemConfigResponse));
        Assert.DoesNotContain(db.MappingColumns, column => column.EntityName == typeof(SystemConfigResponse).Name);
        var visibleIds = db.Queryable<SystemConfigEntity>().Where(row => row.Id > 0).Select(row => row.Id);

        // 三种生产形态：无 MergeTable；日志页的 MergeTable + ClearFilter；通用服务的 MergeTable + ClearFilter + In 范围交集
        var plain = db.Queryable<SystemConfigEntity>().Select<SystemConfigResponse>().ApplyPageOrder("createdTime", descending: true).ToSqlString();
        var merged = db.Queryable<SystemConfigEntity>().Select<SystemConfigResponse>().MergeTable().ClearFilter().ApplyPageOrder(null, descending: false).ToSqlString();
        var scoped = db.Queryable<SystemConfigEntity>().Select<SystemConfigResponse>().MergeTable().ClearFilter()
            .In(row => row.Id, visibleIds).ApplyPageOrder("name", descending: true).ToSqlString();

        // 投影别名为小写引号标识符；无 MergeTable 时 PostgreSQL 按输出别名解析，MergeTable 之后派生表的列就是别名，两者都不能引用实体的下划线列名
        Assert.Contains("\"created_time\" AS \"createdtime\"", plain, StringComparison.Ordinal);
        Assert.Equal("ORDER BY \"createdtime\" DESC,\"id\" DESC", OrderClause(plain));
        Assert.Equal("ORDER BY \"createdtime\" DESC,\"id\" DESC", OrderClause(merged));
        Assert.Equal("ORDER BY \"name\" DESC,\"id\" DESC", OrderClause(scoped));
    }

    [Fact]
    public void EntityColumns_KeepSnakeCase_WhileProjectionTypes_DoNot()
    {
        using var db = OpenConfiguredClient();

        Assert.Equal("created_time", db.EntityMaintenance.GetEntityInfoNoCache(typeof(SystemConfigEntity)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
        Assert.Equal("created_time", db.EntityMaintenance.GetEntityInfoNoCache(typeof(LogOperationEntity)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
        Assert.Equal(nameof(EntityBase.CreatedTime), db.EntityMaintenance.GetEntityInfoNoCache(typeof(SystemConfigResponse)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
        Assert.Equal(nameof(EntityBase.CreatedTime), db.EntityMaintenance.GetEntityInfoNoCache(typeof(LogOperationFields)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
        // 继承实体的 Response 只要不自己声明 [SugarTable]，同样是投影 DTO：MergeTable 后按属性名命中别名
        Assert.Equal(nameof(EntityBase.CreatedTime), db.EntityMaintenance.GetEntityInfoNoCache(typeof(GameAnnouncementResponse)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
        Assert.Equal(nameof(EntityBase.CreatedTime), db.EntityMaintenance.GetEntityInfoNoCache(typeof(GamePlayerOrderDetailResponse)).Single(nameof(EntityBase.CreatedTime)).DbColumnName);
    }

    private static SqlSugarClient OpenConfiguredClient()
    {
        var config = new ConnectionConfig
        {
            DbType = DbType.PostgreSQL,
            ConnectionString = "Host=127.0.0.1;Port=1;Database=gfx;Username=gfx;Password=gfx",
            IsAutoCloseConnection = true,
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        return new SqlSugarClient(config);
    }

    private static string OrderClause(string sql)
    {
        var index = sql.IndexOf("ORDER BY", StringComparison.OrdinalIgnoreCase);
        Assert.True(index >= 0, sql);
        return sql[index..].Trim();
    }
}

internal static class EntityColumnInfoExtensions
{
    public static EntityColumnInfo Single(this EntityInfo info, string propertyName)
        => info.Columns.Single(column => column.PropertyName == propertyName);
}

public sealed class PageOrderingRow
{
    public long Id { get; set; }

    public long CreatedTime { get; set; }

    public string? Name { get; set; }
}

public sealed class PageOrderingNoIdRow
{
    public string? Label { get; set; }
}
