using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringChopTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "string-chop.json")));
        foreach (var row in data.RootElement.EnumerateArray())
            yield return [row[0].GetString()!, row[1].GetString()!, row[2].Deserialize<string[]>()!, row[3].GetString()!];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void RemovesFirstMatchingAffix(string side, string subject, string[] needles, string expected) =>
        Assert.Equal(expected, side == "start" ? Str.ChopStart(subject, needles) : Str.ChopEnd(subject, needles));
}
