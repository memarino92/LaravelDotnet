using System.Text;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleOutputWrapperTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-output-wrapping.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }

    [Theory, MemberData(nameof(Cases))]
    public void WrapMatchesPinnedSymfony(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement;
        var bytes = Convert.FromBase64String(row.GetProperty("input").GetString()!);
        var expected = Encoding.UTF8.GetString(Convert.FromBase64String(row.GetProperty("result").GetString()!));
        var width = row.GetProperty("width").GetInt32(); var cut = row.GetProperty("cut").GetBoolean(); var lineBreak = row.GetProperty("break").GetString()!;
        Assert.Equal(expected, ConsoleOutputWrapper.Wrap(bytes, width, lineBreak, cut));
        if (row.GetProperty("utf8").GetBoolean()) Assert.Equal(expected, ConsoleOutputWrapper.Wrap(Encoding.UTF8.GetString(bytes), width, lineBreak, cut));
    }

    [Fact]
    public void InvalidClrArgumentsAreRejectedAndZeroWidthPreservesText()
    {
        Assert.Throws<ArgumentNullException>(() => ConsoleOutputWrapper.Wrap((string)null!, 8));
        Assert.Throws<ArgumentNullException>(() => ConsoleOutputWrapper.Wrap("text", 8, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsoleOutputWrapper.Wrap("text", -1));
        Assert.Equal("one\r\ntwo\n", ConsoleOutputWrapper.Wrap("one\r\ntwo\n", 0, "<br>"));
    }
}
