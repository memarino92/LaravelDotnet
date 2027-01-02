using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Pagination;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class SimplePaginatorTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "simple-paginator.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Read(pair.Value)),
        JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(), JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null,
    };
    private static void EqualJson(JsonElement expected, object? actual)
        => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonSerializer.SerializeToNode(actual)), "Native and CLR pagination values differ.");
    [Theory, MemberData(nameof(Cases))]
    public void SimplePaginationMatchesPinnedLaravelMetadataAndMutations(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var options = (Dictionary<string, object?>)Read(row.GetProperty("options"))!;
        var paginator = new Paginator<string>(row.GetProperty("items").EnumerateArray().Select(item => item.GetString()!), row.GetProperty("perPage").GetInt32(),
            row.GetProperty("page").ValueKind == JsonValueKind.Null ? null : row.GetProperty("page").GetInt32(), options, name => name == "comments" ? 2 : 3);
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            switch (frame.GetProperty("action").GetString())
            {
                case "append": Assert.Same(paginator, paginator.Appends(new Dictionary<string, object?> { ["page"] = 99, ["comments"] = 88, ["filter"] = new Dictionary<string, object?> { ["tag"] = new[] { "a b", "日本" } }, ["empty"] = null })); break;
                case "zeroFragment": paginator.Fragment("0"); break;
                case "fragment": paginator.Fragment("section"); break;
                case "rename": paginator.SetPageName("comments"); break;
                case "toggle": paginator.HasMorePagesWhen(!paginator.HasMorePages); break;
                case "through": Assert.Same(paginator, paginator.Through((item, position) => position + ":" + item.ToUpperInvariant())); break;
                case "path": paginator.WithPath("/changed///"); break;
            }
            EqualJson(frame.GetProperty("array"), paginator.ToDictionary());
            EqualJson(frame.GetProperty("options"), paginator.Options.Count == 0 ? Array.Empty<object?>() : (object)paginator.Options);
            EqualJson(frame.GetProperty("range"), paginator.GetUrlRange(3, 1));
            Assert.Equal(frame.GetProperty("urlZero").GetString(), paginator.Url(0)); Assert.Equal(frame.GetProperty("fragment").GetString(), paginator.FragmentValue);
            Assert.Equal(frame.GetProperty("hasMore").GetBoolean(), paginator.HasMorePages); Assert.Equal(frame.GetProperty("hasPages").GetBoolean(), paginator.HasPages);
            Assert.Equal(frame.GetProperty("first").GetBoolean(), paginator.OnFirstPage); Assert.Equal(frame.GetProperty("last").GetBoolean(), paginator.OnLastPage); Assert.Equal(frame.GetProperty("count").GetInt32(), paginator.Count);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("json").GetString()!), JsonNode.Parse(paginator.ToJson())));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("pretty").GetString()!), JsonNode.Parse(paginator.ToPrettyJson())));
            Assert.Contains("\n    ", paginator.ToPrettyJson()); Assert.Equal(paginator.Items, paginator.ToArray());
        }
    }
    [Fact]
    public void DefaultPageAndLookAheadConsumeTheInputOnce()
    {
        var enumerations = 0;
        IEnumerable<int> Items() { Assert.Equal(1, ++enumerations); yield return 10; yield return 20; yield return 30; }
        var paginator = new Paginator<int>(Items(), 2); Assert.Equal(1, paginator.CurrentPage); Assert.Equal(new[] { 10, 20 }, paginator); Assert.True(paginator.HasMorePages);
        Assert.Equal("/?page=2", paginator.NextPageUrl); Assert.Null(paginator.PreviousPageUrl);
    }
    [Fact]
    public void OptionsAreSnapshotsAndFailedTransformationKeepsItems()
    {
        var options = new Dictionary<string, object?> { ["path"] = "/original/", ["query"] = new Dictionary<string, object?> { ["tag"] = "first" } };
        var paginator = new Paginator<int>(new[] { 1, 2, 3 }, 2, 1, options); options["path"] = "/other"; ((Dictionary<string, object?>)options["query"]!)["tag"] = "changed";
        Assert.Equal("/original?tag=first&page=1", paginator.Url(1));
        Assert.Throws<InvalidOperationException>(() => paginator.Through(item => item == 2 ? throw new InvalidOperationException("failed") : item * 10)); Assert.Equal(new[] { 1, 2 }, paginator.Items);
    }
}
