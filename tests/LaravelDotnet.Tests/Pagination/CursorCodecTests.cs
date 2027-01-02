using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Pagination;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Pagination;

public sealed class CursorCodecTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "pagination-cursor-codec.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(pair => pair.Name, pair => Read(pair.Value)), JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number => value.GetDouble(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null,
    };
    private static void Snapshot(JsonElement expected, Cursor? actual)
    {
        if (expected.ValueKind == JsonValueKind.Null) { Assert.Null(actual); return; }
        Assert.NotNull(actual); Assert.Equal(expected.GetProperty("encoded").GetString(), actual.Encode());
        Assert.Equal(expected.GetProperty("next").GetBoolean(), actual.PointsToNextItems); Assert.Equal(expected.GetProperty("previous").GetBoolean(), actual.PointsToPreviousItems);
        Assert.Equal(expected.GetProperty("array").EnumerateObject().Select(pair => pair.Name), actual.ToDictionary().Keys);
    }
    [Theory, MemberData(nameof(Cases))]
    public void TokensDecodingDirectionAndParameterAccessMatchPinnedLaravel(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        if (row.GetProperty("kind").GetString() == "decode") { Snapshot(row.GetProperty("expected"), Cursor.FromEncoded(Read(row.GetProperty("input")))); return; }
        var parameters = (Dictionary<string, object?>)Read(row.GetProperty("parameters"))!;
        if (row.GetProperty("float").GetString() is { } bits) parameters["value"] = BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        var cursor = new Cursor(parameters, row.GetProperty("next").GetBoolean()); Snapshot(row.GetProperty("expected"), cursor);
        var names = row.GetProperty("names").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetInt64().ToString(CultureInfo.InvariantCulture)).ToArray();
        var actualValues = new Collection(cursor.Parameters(names)).ToJson();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(row.GetProperty("values").GetRawText()), JsonNode.Parse(actualValues)));
        Snapshot(row.GetProperty("decoded"), Cursor.FromEncoded(cursor.Encode()));
        Assert.Equal("Unable to find parameter [missing] in pagination item.", Assert.Throws<KeyNotFoundException>(() => cursor.Parameter("missing")).Message);
    }
    [Fact]
    public void NestedParametersAreCapturedAndReturnedAsSnapshots()
    {
        var nested = new Dictionary<string, object?> { ["value"] = "before" }; var cursor = new Cursor(new Dictionary<string, object?> { ["nested"] = nested });
        nested["value"] = "changed"; var first = Assert.IsType<Dictionary<string, object?>>(cursor.Parameter("nested")); Assert.Equal("before", first["value"]);
        first["value"] = "returned change"; Assert.Equal("before", Assert.IsType<Dictionary<string, object?>>(cursor.Parameter("nested"))["value"]);
        using var document = JsonDocument.Parse(new Collection(cursor).ToJson()); Assert.True(document.RootElement.GetProperty("_pointsToNextItems").GetBoolean());
    }
}
