using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class FluentTemporalTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fluent-temporal.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetProperty("source").GetString()!, fixture.RootElement.GetProperty("now").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void TemporalAccessMatchesPinnedLaravel(int index, string source, string now, string json)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(json);
        var previous = Date.SetTimeProvider(new FixedClock(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));
        var instances = new Dictionary<int, Fluent>();
        try
        {
            foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
            {
                var id = step.GetProperty("id").GetInt32();
                if (step.GetProperty("op").GetString() == "new-fluent")
                { instances[id] = new Fluent((Dictionary<string, object?>)UriValueTests.Decode(step.GetProperty("attributes"))!); continue; }
                var method = step.GetProperty("method").GetString()!;
                var arguments = step.GetProperty("arguments").EnumerateArray().Select(UriValueTests.Decode).ToArray();
                object? Invoke() => method == "date" ? instances[id].Date((string)arguments[0]!, arguments.Length > 1 ? (string?)arguments[1] : null, arguments.Length > 2 ? arguments[2] : null) : instances[id].Interval((string)arguments[0]!, arguments.Length > 1 ? arguments[1] : null);
                if (step.TryGetProperty("error", out var error))
                {
                    if (error.GetString() is "TypeError" or "ValueError") Assert.Throws<ArgumentException>(() => Invoke());
                    else Assert.Throws<FormatException>(() => Invoke());
                    continue;
                }
                UriValueTests.Compare(step.GetProperty("result"), Invoke(), source + " " + index + " " + method);
            }
        }
        finally { Date.SetTimeProvider(previous); }
    }
    [Fact]
    public void DirectDateObjectsPreserveInstantsAndTemporalFieldsUseDotPaths()
    {
        var date = new DateTimeOffset(2020, 1, 1, 12, 30, 0, TimeSpan.FromHours(3.5));
        Assert.Equal(date.Offset, Date.Parse((object)date).Offset);
        var utc = Date.Parse((object)date, timezone: "UTC");
        Assert.Equal(date, utc); Assert.Equal(TimeSpan.Zero, utc.Offset);
        var fields = new Fluent(new Dictionary<string, object?> { ["nested"] = new Dictionary<string, object?> { ["date"] = -1.5, ["duration"] = "P1Y2M" } });
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(-1.5), fields.Date("nested.date"));
        Assert.Equal(2, fields.Interval("nested.duration")!.Months);
        Assert.Null(fields.Date("missing", timezone: "Invalid/Zone"));
        Assert.Throws<FormatException>(() => Date.Parse((object)1, timezone: "Invalid/Zone"));
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
