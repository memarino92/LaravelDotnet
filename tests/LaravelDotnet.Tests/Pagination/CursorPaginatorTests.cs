using LaravelDotnet.Pagination;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class CursorPaginatorTests
{
    private static IReadOnlyDictionary<string, object?> Parameters(int id) =>
        new Dictionary<string, object?> { ["id"] = id };

    [Fact]
    public void TrimsLookAheadAndBuildsForwardCursors()
    {
        var first = new CursorPaginator<int>([1, 2, 3], 2, Parameters);
        Assert.Equal(new[] { 1, 2 }, first.Items);
        Assert.Null(first.PreviousCursor);
        Assert.Equal(2, first.NextCursor!.Parameter("id"));
        Assert.True(first.HasMorePages);
        var last = new CursorPaginator<int>([3], 2, Parameters, first.NextCursor);
        Assert.Null(last.NextCursor);
        Assert.Equal(3, last.PreviousCursor!.Parameter("id"));
        Assert.True(last.OnLastPage);
    }

    [Fact]
    public void ReversesPreviousPagesAndHonorsTheBeginning()
    {
        var backwards = new Cursor(new Dictionary<string, object?> { ["id"] = 5 }, false);
        var page = new CursorPaginator<int>([4, 3, 2], 2, Parameters, backwards);
        Assert.Equal(new[] { 3, 4 }, page.Items);
        Assert.Equal(3, page.PreviousCursor!.Parameter("id"));
        Assert.Equal(4, page.NextCursor!.Parameter("id"));
        var first = new CursorPaginator<int>([2, 1], 2, Parameters, backwards);
        Assert.True(first.OnFirstPage);
        Assert.Null(first.PreviousCursor);
        Assert.NotNull(first.NextCursor);
        var empty = new CursorPaginator<int>([], 2, Parameters);
        Assert.Null(empty.NextCursor);
        Assert.Null(empty.PreviousCursor);
    }
}
