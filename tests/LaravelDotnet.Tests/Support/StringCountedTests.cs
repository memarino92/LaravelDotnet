using System.Collections;
using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Tests.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class StringCountedTests
{
    private sealed class CountOnly : IReadOnlyCollection<string>
    {
        public int Count => 2;
        public IEnumerator<string> GetEnumerator() => throw new InvalidOperationException("Count metadata must avoid enumeration.");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-counted.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void PinnedCountedLabels(int _, string json)
    {
        using var fixture = JsonDocument.Parse(json);
        var row = fixture.RootElement;
        var word = row.GetProperty("word").GetString()!;
        var count = row.GetProperty("count");
        var actual = count.ValueKind == JsonValueKind.Number ? Str.Counted(word, count.GetInt64())
            : Str.Counted(word, new Collection(FilePresenceValidationTests.Native(count)));
        Assert.Equal(row.GetProperty("expected").GetString(), actual);
    }
    [Fact]
    public void CountsUseMetadataOrConsumeDeferredInputsOnce()
    {
        Assert.Equal("2 orders", Str.Counted("order", new CountOnly()));
        var visits = 0;
        IEnumerable<int> Source() { visits++; yield return 1; yield return 2; yield return 3; }
        Assert.Equal("3 children", Str.Counted("child", Source()));
        Assert.Equal(1, visits);
        Assert.Throws<ArgumentNullException>(() => Str.Counted("order", (IEnumerable<string>)null!));
    }
}
