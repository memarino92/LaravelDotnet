using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class CalendarIntervalTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interval-values.json")));
        foreach (var row in fixture.RootElement.GetProperty("directCases").EnumerateArray()) yield return [row.GetProperty("method").GetString()!, row.GetProperty("input").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void DirectParsingMatchesPinnedCarbon(string method, string input, string json)
    {
        using var fixture = JsonDocument.Parse(json); var row = fixture.RootElement; var bytes = Convert.FromBase64String(input);
        CalendarInterval? Parse() => method == "make" ? CalendarInterval.Make(bytes.AsSpan()) : CalendarInterval.FromString(bytes.AsSpan());
        if (row.TryGetProperty("error", out _)) { Assert.Throws<FormatException>(() => Parse()); return; }
        UriValueTests.Compare(row.GetProperty("result"), Parse(), method + " " + input);
    }
    [Fact]
    public void CalendarComponentsStayIndependentAndOnlyFixedDurationsConvertToTimeSpan()
    {
        var minutes = CalendarInterval.Make("90 minutes")!; Assert.Equal(90, minutes.Minutes); Assert.Equal(0, minutes.Hours);
        Assert.Equal(TimeSpan.FromMinutes(90), minutes.ToTimeSpan());
        Assert.Throws<InvalidOperationException>(() => CalendarInterval.Make("P1M")!.ToTimeSpan());
        var changed = minutes with { Minutes = 5 }; Assert.Equal(90, minutes.Minutes); Assert.Equal(5, changed.Minutes);
        var copy = CalendarInterval.Make(minutes)!; Assert.NotSame(minutes, copy); Assert.Equal(minutes, copy);
        Assert.Null(CalendarInterval.Make((object?)null)); Assert.Null(CalendarInterval.Make(90));
        Assert.Equal(TimeSpan.FromMinutes(90), CalendarInterval.Make(TimeSpan.FromMinutes(90))!.ToTimeSpan());
        Assert.Equal(1, CalendarInterval.Make(IntervalUnit.Hour)!.Hours);
        Assert.Equal(-TimeSpan.FromSeconds(1), new CalendarInterval(Seconds: 1, Invert: true).ToTimeSpan());
        Assert.Null(new UriValue("/?empty=").Query().Interval("empty", "invalid"));
    }
}
