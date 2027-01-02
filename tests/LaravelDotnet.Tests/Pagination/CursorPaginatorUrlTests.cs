using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database;
using LaravelDotnet.Pagination;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class CursorPaginatorUrlTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cursor-paginator-urls.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Read(pair.Value)), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null,
    };
    [Theory, MemberData(nameof(Cases))]
    public void CursorMetadataUrlsFlagsAndTransformsMatchPinnedLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var options = (Dictionary<string, object?>)Read(row.GetProperty("options"))!;
        var names = options.TryGetValue("parameters", out var fields) ? ((object?[])fields!).Select(value => (string)value!).ToArray() : [];
        IReadOnlyDictionary<string, object?> Parameters(Dictionary<string, object?> item) => names.ToDictionary(name => name, name => item.GetValueOrDefault(name) ?? item[name[(name.LastIndexOf('.') + 1)..]]);
        var cursor = row.GetProperty("direction").ValueKind == JsonValueKind.Null ? null : new Cursor(new Dictionary<string, object?> { ["id"] = 5 }, row.GetProperty("direction").GetBoolean());
        var page = new CursorPaginator<Dictionary<string, object?>>(row.GetProperty("items").EnumerateArray().Select(item => (Dictionary<string, object?>)Read(item)!), row.GetProperty("perPage").GetInt32(), Parameters, cursor, options);
        Assert.Same(cursor, page.CurrentCursor);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            switch (frame.GetProperty("action").GetString())
            {
                case "append": page.Appends(new Dictionary<string, object?> { ["cursor"] = 99, ["after"] = 88, ["5"] = "numeric", ["filter"] = new Dictionary<string, object?> { ["tag"] = new[] { "a b", "日本" } } }); break;
                case "path": page.WithPath("/changed///"); break; case "rename": page.SetCursorName("after"); break;
                case "hostQuery": page.WithQueryString(new Dictionary<string, object?> { ["cursor"] = "host cursor", ["after"] = "host after", ["host"] = "a b" }); break;
                case "zeroFragment": page.Fragment("0"); break; case "fragment": page.Fragment("part"); break;
                case "through": Assert.Same(page, page.Through(item => new Dictionary<string, object?>(item) { ["id"] = Convert.ToInt64(item["id"]) + 2 })); break;
            }
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(page.ToJson())), "Expected: " + frame.GetProperty("array").GetRawText() + " Actual: " + page.ToJson());
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("pretty").GetString()!), JsonNode.Parse(page.ToPrettyJson())));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(page.Options.Count == 0 ? Array.Empty<object?>() : (object)page.Options)));
            Assert.Equal(frame.GetProperty("emptyUrl").GetString(), page.Url(null)); Assert.Equal(frame.GetProperty("fragment").GetString(), page.FragmentValue);
            Assert.Equal(frame.GetProperty("hasPages").GetBoolean(), page.HasPages); Assert.Equal(frame.GetProperty("hasMore").GetBoolean(), page.HasMorePages);
            Assert.Equal(frame.GetProperty("first").GetBoolean(), page.OnFirstPage); Assert.Equal(frame.GetProperty("last").GetBoolean(), page.OnLastPage); Assert.Equal(page.Items, page.ToArray());
        }
    }
    [Fact]
    public void SqliteCursorPagesRoundTripThroughUrlTokensInBothDirections()
    {
        using var db = LaravelDotnet.Tests.Database.SimplePaginationTests.Database();
        var first = new SqliteQueryBuilder("users").OrderBy("id").CursorPaginate(db, 2).SetPath("/users");
        Assert.Equal("/users?cursor=" + first.NextCursor!.Encode(), first.NextPageUrl);
        var second = new SqliteQueryBuilder("users").OrderBy("id").CursorPaginate(db, 2, Cursor.FromEncoded(first.NextCursor.Encode()));
        Assert.Equal(new object?[] { 3L, 4L }, second.Items.Select(item => item["id"]));
        var returned = new SqliteQueryBuilder("users").OrderBy("id").CursorPaginate(db, 2, Cursor.FromEncoded(second.PreviousCursor!.Encode()));
        Assert.Equal(new object?[] { 1L, 2L }, returned.Items.Select(item => item["id"])); Assert.True(returned.OnFirstPage); Assert.True(returned.HasPages); Assert.NotNull(returned.NextPageUrl); Assert.Null(returned.PreviousPageUrl);
    }
    [Fact]
    public void ParameterAndOptionSnapshotsRemainIndependent()
    {
        var selected = new Dictionary<string, object?> { ["id"] = "日本/" }; var query = new Dictionary<string, object?> { ["q"] = "before" };
        var cursor = new Cursor(new Dictionary<string, object?> { ["id"] = 5 }, false);
        var page = new CursorPaginator<int>(new[] { 1, 2 }, 2, _ => selected, cursor, new Dictionary<string, object?> { ["query"] = query });
        query["q"] = "changed"; var captured = page.GetParametersForItem(1); selected["id"] = "changed"; Assert.Equal("日本/", captured["id"]);
        Assert.Equal("/?q=before", page.Url(null)); var itemCursor = page.GetCursorForItem(1, false); Assert.True(itemCursor.PointsToPreviousItems); Assert.Equal("changed", itemCursor.Parameter("id"));
    }
    [Fact]
    public void AspNetQueryValuesKeepTheirStringDecodingContract()
    {
        var token = new Cursor(new Dictionary<string, object?> { ["id"] = 42 }).Encode(); var value = new Microsoft.Extensions.Primitives.StringValues(token);
        Assert.Equal(42L, Cursor.FromEncoded(value)!.Parameter("id")); Assert.Equal(42L, Cursor.FromEncoded((object)value)!.Parameter("id"));
        Assert.Null(Cursor.FromEncoded(Microsoft.Extensions.Primitives.StringValues.Empty));
        Assert.Null(Cursor.FromEncoded(new Microsoft.Extensions.Primitives.StringValues(new[] { token, token })));
    }
}
