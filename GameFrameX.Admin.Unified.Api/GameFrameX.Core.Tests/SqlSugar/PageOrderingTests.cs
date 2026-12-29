using GameFrameX.Core.SqlSugar;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class PageOrderingTests
{
    [Theory]
    [InlineData("name")]
    [InlineData("NAME")]
    [InlineData("Name")]
    public void BuildPageOrder_MatchesPropertyIgnoringCase_AndEmitsCanonicalName(string orderBy)
    {
        Assert.Equal("Name ASC, Id DESC", PageOrdering.BuildPageOrder(typeof(PageOrderingRow), orderBy, descending: false));
    }

    [Fact]
    public void BuildPageOrder_AppliesDescendingDirection()
    {
        Assert.Equal("Name DESC, Id DESC", PageOrdering.BuildPageOrder(typeof(PageOrderingRow), "Name", descending: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NotAProperty")]
    public void BuildPageOrder_FallsBackToDefaultDescending_WhenFieldIsMissing(string? orderBy)
    {
        Assert.Equal("CreatedTime DESC, Id DESC", PageOrdering.BuildPageOrder(typeof(PageOrderingRow), orderBy, descending: false));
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
    public void BuildPageOrder_NeverEchoesCallerText(string orderBy)
    {
        var order = PageOrdering.BuildPageOrder(typeof(PageOrderingRow), orderBy, descending: false);

        Assert.Equal("CreatedTime DESC, Id DESC", order);
    }

    [Fact]
    public void BuildPageOrder_OmitsTieBreaker_WhenSortingById()
    {
        Assert.Equal("Id DESC", PageOrdering.BuildPageOrder(typeof(PageOrderingRow), "Id", descending: true));
        Assert.Equal("Id ASC", PageOrdering.BuildPageOrder(typeof(PageOrderingRow), "id", descending: false));
    }

    [Fact]
    public void BuildPageOrder_OmitsTieBreaker_WhenOutputHasNoId()
    {
        Assert.Equal("Label DESC", PageOrdering.BuildPageOrder(typeof(PageOrderingNoIdRow), null, descending: false, defaultField: "Label"));
    }

    [Fact]
    public void BuildPageOrder_Throws_WhenDefaultFieldIsNotAProperty()
    {
        Assert.Throws<ArgumentException>(() => PageOrdering.BuildPageOrder(typeof(PageOrderingRow), null, descending: false, defaultField: "Missing"));
    }

    [Fact]
    public void ApplyPageOrder_EmitsOrderByAfterProjection_ForPostgreSQL()
    {
        var config = new ConnectionConfig
        {
            DbType = DbType.PostgreSQL,
            ConnectionString = "Host=127.0.0.1;Port=1;Database=gfx;Username=gfx;Password=gfx",
            IsAutoCloseConnection = true,
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        using var db = new SqlSugarClient(config);

        var plain = db.Queryable<PageOrderingRow>().Select<PageOrderingRow>().ApplyPageOrder("name", descending: false).ToSqlString();
        var merged = db.Queryable<PageOrderingRow>().Select<PageOrderingRow>().MergeTable().ApplyPageOrder("name", descending: false).ToSqlString();

        // SqlSugar 的 PostgreSQL 投影别名是小写引号标识符，不加引号的 ORDER BY 折叠为小写后恰好命中；别名大小写一旦变化，这里先失败。
        Assert.Contains("AS \"createdtime\"", plain, StringComparison.Ordinal);
        Assert.Contains("ORDER BY Name ASC, Id DESC", plain, StringComparison.Ordinal);
        Assert.Contains("MergeTable", merged, StringComparison.Ordinal);
        Assert.Contains("ORDER BY Name ASC, Id DESC", merged, StringComparison.Ordinal);
    }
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
