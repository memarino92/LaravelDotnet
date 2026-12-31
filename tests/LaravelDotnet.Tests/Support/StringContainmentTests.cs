using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringContainmentTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-containment.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedContainment(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var haystack = row.GetProperty("haystack").GetString();
        var needles = FilePresenceValidationTests.Native(row.GetProperty("needles"));
        var original = needles;
        IEnumerable<object?> Generate() { foreach (var value in (object?[])original!) yield return value; }
        needles = row.GetProperty("kind").GetString() switch { "collection" => new Collection(needles), "generator" => Generate(), _ => needles };
        var ignoreCase = row.GetProperty("ignoreCase").GetBoolean();
        var actual = row.GetProperty("method").GetString() switch
        {
            "contains" => Str.Contains(haystack, needles, ignoreCase), "containsAll" => Str.ContainsAll(haystack, needles!, ignoreCase),
            "doesntContain" => Str.DoesntContain(haystack, needles, ignoreCase), _ => throw new InvalidOperationException("Unported containment method.")
        };
        Assert.Equal(row.GetProperty("expected").GetBoolean(), actual);
    }

    [Fact]
    public void NeedleEnumerationShortCircuitsAndDisposes()
    {
        var visits = 0;
        var disposals = 0;
        IEnumerable<string> Source(string first)
        {
            try { visits++; yield return first; throw new InvalidOperationException("unselected needle"); }
            finally { disposals++; }
        }
        Assert.True(Str.Contains("found", Source("found")));
        Assert.Equal(1, visits); Assert.Equal(1, disposals);
        Assert.False(Str.ContainsAll("found", Source("missing")));
        Assert.Equal(2, visits); Assert.Equal(2, disposals);
        Assert.False(Str.Contains(null, Source("unused")));
        Assert.Equal(2, visits);
        Assert.False(Str.ContainsAll(null, Source("unused")));
        Assert.Equal(3, visits); Assert.Equal(3, disposals);
        Assert.True(Str.Contains("found", new Dictionary<string, string> { ["ignored-key"] = "found" }));
        Assert.False(Str.Contains("value", null));
        Assert.Throws<ArgumentException>(() => Str.ContainsAll("value", "value"));
        Assert.Throws<ArgumentNullException>(() => Str.ContainsAll("value", null!));
    }
}
