using Xunit;
using LaravelDotnet.Pagination;

namespace LaravelDotnet.Tests.Pagination;

public sealed class LengthAwarePaginatorTests
{
    [Fact]
    public void ReportsCurrentAndLastPageInformation()
    {
        var page = new LengthAwarePaginator<string>(["item1", "item2", "item3", "item4"], 4, 2, 2);
        Assert.Equal(2, page.LastPage);
        Assert.Equal(2, page.CurrentPage);
        Assert.True(page.HasPages);
        Assert.False(page.HasMorePages);
        Assert.True(page.OnLastPage);
        Assert.False(page.OnFirstPage);
        Assert.Equal(4, page.Items.Count);
    }

    [Fact]
    public void HandlesEmptyResultsAndZeroPageSize()
    {
        var empty = new LengthAwarePaginator<string>([], 0, 2);
        Assert.Equal(1, empty.LastPage);
        Assert.False(empty.HasPages);
        Assert.Null(empty.FirstItem);
        Assert.Null(empty.LastItem);
        Assert.Equal(4, new LengthAwarePaginator<string>(["a"], 4, 0).LastPage);
        Assert.Equal(1, new LengthAwarePaginator<string>([], 0, 2, -1).CurrentPage);
    }
}
