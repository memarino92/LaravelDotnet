using Xunit;
using LaravelDotnet.Pagination;

namespace LaravelDotnet.Tests.Pagination;

public sealed class LengthAwarePaginatorTests
{
    [Fact]
    public void SerializesPageMetadataAndSlidingLinks()
    {
        var page = new LengthAwarePaginator<string>(["a"], 100, 1, 50).OnEachSide(1);
        var links = page.LinkCollection();
        Assert.Equal(new[] { "&laquo; Previous", "1", "2", "...", "49", "50", "51", "...", "99", "100", "Next &raquo;" },
            links.Select(link => link["label"]));
        Assert.True((bool)links[5]["active"]!);
        using var json = System.Text.Json.JsonDocument.Parse(page.ToJson());
        Assert.Equal(100, json.RootElement.GetProperty("total").GetInt64());
        Assert.Equal("a", json.RootElement.GetProperty("data")[0].GetString());
        Assert.Equal(50, json.RootElement.GetProperty("from").GetInt64());
        Assert.Equal(11, json.RootElement.GetProperty("links").GetArrayLength());
        var empty = new LengthAwarePaginator<string>([], 0, 15).ToDictionary();
        Assert.Null(empty["from"]);
        Assert.Null(empty["next_page_url"]);
    }

    [Fact]
    public void GeneratesInclusiveUrlRangesAndEnumeratesPageItems()
    {
        var page = new LengthAwarePaginator<string>(["a", "b"], 8, 2).SetPath("/users").SetPageName("p");
        Assert.Equal(new[] { 2, 3, 4 }, page.GetUrlRange(2, 4).Keys);
        Assert.Equal("/users?p=3", page.GetUrlRange(2, 4)[3]);
        Assert.Equal(new[] { 3, 2, 1 }, page.GetUrlRange(3, 1).Keys);
        Assert.Single(page.GetUrlRange(2, 2));
        Assert.Equal(2, page.Count);
        Assert.Equal("a", page[0]);
        Assert.Equal(new[] { "a", "b" }, page.ToArray());
    }

    [Fact]
    public void GeneratesUrlsWithCustomNamesQueriesAndFragments()
    {
        var page = new LengthAwarePaginator<string>(["a"], 4, 2, 2)
            .SetPath("http://website.com").SetPageName("foo");
        Assert.Equal("http://website.com?foo=2", page.Url(page.CurrentPage));
        Assert.Equal("http://website.com?foo=1", page.Url(-1));
        Assert.Equal("http://website.com?foo=1", page.PreviousPageUrl);
        Assert.Null(page.NextPageUrl);
        page.SetPath("http://website.com?key=value%20with%20spaces");
        Assert.Equal("http://website.com?key=value%20with%20spaces&foo=2", page.Url(2));
        page.SetPath("/users/").Appends(new Dictionary<string, string?> { ["search"] = "a b", ["foo"] = "99" }).Fragment("results");
        Assert.Equal("/users?search=a%20b&foo=2#results", page.Url(2));
        var first = new LengthAwarePaginator<string>(["a"], 4, 2);
        Assert.Null(first.PreviousPageUrl);
        Assert.Equal("/?page=2", first.NextPageUrl);
    }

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
