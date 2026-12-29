using GameFrameX.Core.SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public class SqlSugarPagedExtensionsTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    public void ToPagedList_WithInvalidPageIndex_Throws(int pageIndex, int pageSize)
    {
        var items = Enumerable.Range(1, 10);

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => items.ToPagedList(pageIndex, pageSize));

        Assert.Equal("pageIndex", exception.ParamName);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, SqlSugarPagedExtensions.MaxPageSize + 1)]
    public void ToPagedList_WithInvalidPageSize_Throws(int pageIndex, int pageSize)
    {
        var items = Enumerable.Range(1, 10);

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => items.ToPagedList(pageIndex, pageSize));

        Assert.Equal("pageSize", exception.ParamName);
    }

    [Fact]
    public void ToPagedList_WithValidPaging_ReturnsExpectedPage()
    {
        var items = Enumerable.Range(1, 10);

        var result = items.ToPagedList(2, 3);

        Assert.Equal(2, result.Page);
        Assert.Equal(3, result.PageSize);
        Assert.Equal(10, result.Total);
        Assert.Equal(4, result.TotalPages);
        Assert.True(result.HasPrevPage);
        Assert.True(result.HasNextPage);
        Assert.Equal(new[] { 4, 5, 6, }, result.Items);
    }

    [Fact]
    public void CursorPage_UsesBoundaryPairAndReadsOnlyOneExtraItem()
    {
        var read = 0;
        var source = Enumerable.Range(1, 10).Select(value =>
        {
            read++;
            return value;
        });
        var (items, cursor) = source.ToCursorPage(2, (last, next) => $"{last}:{next}");
        Assert.Equal(new[] { 1, 2 }, items);
        Assert.Equal("2:3", cursor);
        Assert.Equal(3, read);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void CursorPage_LastPageDoesNotEncodeCursor(int count)
    {
        var (items, cursor) = Enumerable.Range(1, count).ToCursorPage(2, (_, _) => throw new InvalidOperationException());
        Assert.Equal(count, items.Count);
        Assert.Null(cursor);
    }

    [Fact]
    public void Page_RejectsOverflowAndEnumeratesDeferredSourceOnce()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SqlSugarPagedExtensions.GetPageOffset(int.MaxValue, 2));
        var read = 0;
        var page = Enumerable.Range(1, 5).Where(_ => ++read <= 5).ToPagedList(2, 2);
        Assert.Equal(5, read);
        Assert.Equal(5, page.Total);
        Assert.Equal(new[] { 3, 4 }, page.Items);
    }
}
