using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Pagination;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class PaginatorOptionsTests
{
    private sealed record Snapshot(string Json, string Pretty, IReadOnlyDictionary<string, object?> Options, IReadOnlyDictionary<int, string> Range, string UrlZero, string? Fragment);
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "paginator-options.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Read(pair.Value)), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.GetInt64(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null,
    };
    private static Dictionary<string, object?> Appended() => new() { ["page"] = 99, ["comments"] = 88, ["5"] = "numeric", ["filter"] = new Dictionary<string, object?> { ["tag"] = new[] { "a b", "日本" } } };
    private static IEnumerable<Snapshot> Replay(JsonElement row)
    {
        var items = row.GetProperty("items").EnumerateArray().Select(item => item.GetString()!).ToArray(); var size = row.GetProperty("perPage").GetInt32();
        int? current = row.GetProperty("page").ValueKind == JsonValueKind.Null ? null : row.GetProperty("page").GetInt32(); var options = (Dictionary<string, object?>)Read(row.GetProperty("options"))!;
        if (row.GetProperty("kind").GetString() == "length")
        {
            var page = new LengthAwarePaginator<string>(items, row.GetProperty("total").GetInt64(), size, current, options, name => name == "comments" ? 2 : 3);
            foreach (var frame in row.GetProperty("frames").EnumerateArray())
            {
                switch (frame.GetProperty("action").GetString())
                {
                    case "append": page.Appends(Appended()); break; case "appendKey": page.Appends("5", "direct"); break;
                    case "path": page.WithPath("/changed///"); break; case "rename": page.SetPageName("comments"); break;
                    case "zeroFragment": page.Fragment("0"); break; case "fragment": page.Fragment("part"); break;
                    case "through": Assert.Same(page, page.Through((item, index) => index + ":" + item.ToUpperInvariant())); break;
                }
                yield return new(page.ToJson(), page.ToPrettyJson(), page.Options, page.GetUrlRange(3, 1), page.Url(0), page.FragmentValue);
            }
        }
        else
        {
            var page = new Paginator<string>(items, size, current, options, name => name == "comments" ? 2 : 3);
            foreach (var frame in row.GetProperty("frames").EnumerateArray())
            {
                switch (frame.GetProperty("action").GetString())
                {
                    case "append": page.Appends(Appended()); break; case "appendKey": page.Appends("5", "direct"); break;
                    case "path": page.WithPath("/changed///"); break; case "rename": page.SetPageName("comments"); break;
                    case "zeroFragment": page.Fragment("0"); break; case "fragment": page.Fragment("part"); break;
                    case "through": Assert.Same(page, page.Through((item, index) => index + ":" + item.ToUpperInvariant())); break;
                }
                yield return new(page.ToJson(), page.ToPrettyJson(), page.Options, page.GetUrlRange(3, 1), page.Url(0), page.FragmentValue);
            }
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void SharedUrlsOptionsTransformsAndJsonMatchPinnedPaginators(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var snapshots = Replay(row).ToArray(); Assert.Equal(row.GetProperty("frames").GetArrayLength(), snapshots.Length);
        foreach (var (frame, actual) in row.GetProperty("frames").EnumerateArray().Zip(snapshots))
        {
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("array").GetRawText()), JsonNode.Parse(actual.Json)), "Expected: " + frame.GetProperty("array").GetRawText() + " Actual: " + actual.Json);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("pretty").GetString()!), JsonNode.Parse(actual.Pretty)));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("options").GetRawText()), JsonSerializer.SerializeToNode(actual.Options.Count == 0 ? Array.Empty<object?>() : (object)actual.Options)));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("range").GetRawText()), JsonSerializer.SerializeToNode(actual.Range)));
            Assert.Equal(frame.GetProperty("urlZero").GetString(), actual.UrlZero); Assert.Equal(frame.GetProperty("fragment").GetString(), actual.Fragment); Assert.Contains("\n    ", actual.Pretty);
        }
    }
    [Fact]
    public void LengthAwareOptionsAndNestedFrameworkSerializationAreSnapshots()
    {
        var query = new Dictionary<string, object?> { ["q"] = "first" }; var options = new Dictionary<string, object?> { ["path"] = "/items/", ["query"] = query };
        var page = new LengthAwarePaginator<int>(new[] { 1, 2, 3 }, 3, 1, null, options); query["q"] = "changed";
        Assert.Equal(3, page.Count); Assert.Equal("/items?q=first&page=1", page.Url(1));
        Assert.Throws<InvalidOperationException>(() => page.Through(item => item == 2 ? throw new InvalidOperationException("failed") : item * 10)); Assert.Equal(new[] { 1, 2, 3 }, page.Items);
        using var document = JsonDocument.Parse(new Fluent(new Dictionary<string, object?> { ["page"] = page }).ToJson());
        Assert.Equal(3, document.RootElement.GetProperty("page").GetProperty("total").GetInt64()); Assert.Equal(3, document.RootElement.GetProperty("page").GetProperty("data").GetArrayLength());
    }
}
