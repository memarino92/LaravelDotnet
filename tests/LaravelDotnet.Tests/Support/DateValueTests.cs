using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public sealed class DateValueTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "date-values.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
            yield return [row.GetProperty("source").GetString()! + (row.GetProperty("stringCalls").GetArrayLength() == 1 ? " " + row.GetProperty("stringCalls")[0].GetProperty("input").GetString() : ""), row.TryGetProperty("now", out var now) ? now.GetString()! : fixture.RootElement.GetProperty("now").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void CreationMatchesPinnedCarbon(string source, string now, string json)
    {
        using var fixture = JsonDocument.Parse(json); var row = fixture.RootElement;
        var previous = Date.SetTimeProvider(new FixedClock(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));
        try
        {
            foreach (var call in row.GetProperty("stringCalls").EnumerateArray())
            {
                var input = new Stringable(Convert.FromBase64String(call.GetProperty("input").GetString()!).AsSpan());
                var format = call.GetProperty("format").GetString(); var timezone = UriValueTests.Decode(call.GetProperty("timezone"));
                if (call.TryGetProperty("error", out _)) { Assert.Throws<FormatException>(() => input.ToDate(format, timezone)); continue; }
                UriValueTests.Compare(call.GetProperty("result"), input.ToDate(format, timezone), source);
            }
            if (row.GetProperty("uriEvents").GetArrayLength() > 0)
                new UriQueryStringTests().InteractionsMatchPinnedLaravel(source, "{\"events\":" + row.GetProperty("uriEvents").GetRawText() + "}");
        }
        finally { Date.SetTimeProvider(previous); }
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    [Fact]
    public async Task ClockAndDefaultTimezoneAreInheritedAndIsolatedAcrossAsyncFlows()
    {
        var previousClock = Date.SetTimeProvider(new FixedClock(DateTimeOffset.Parse("2020-01-01T23:30:45.123456Z", CultureInfo.InvariantCulture)));
        var previousZone = Date.SetTimeZone(TimeZoneInfo.Utc);
        try
        {
            var parent = Date.Parse();
            var children = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(async () =>
            {
                Assert.Equal(parent, Date.Parse());
                Date.SetTimeProvider(new FixedClock(parent.AddDays(index + 1)));
                Date.SetTimeZone(TimeZoneInfo.CreateCustomTimeZone("child", TimeSpan.FromHours(index + 1), "child", "child"));
                await Task.Yield(); return Date.Parse();
            })));
            for (var index = 0; index < children.Length; index++) { Assert.Equal(parent.AddDays(index + 1), children[index]); Assert.Equal(TimeSpan.FromHours(index + 1), children[index].Offset); }
            Assert.Equal(TimeSpan.Zero, Date.Parse().Offset); Assert.Equal(parent, Date.Parse());
            Assert.Equal("2020-01-02", new Stringable("00:15").ToDate(timezone: "Asia/Kathmandu").ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        finally { Date.SetTimeProvider(previousClock); Date.SetTimeZone(previousZone); }
    }
    [Fact]
    public void ClrCalendarBoundsAreExplicit()
    {
        Assert.Equal(1, Date.Parse("0001-01-01").Year); Assert.Equal(9999, Date.Parse("9999-12-31").Year);
        Assert.Throws<FormatException>(() => Date.Parse("0000-01-01"));
        Assert.Throws<FormatException>(() => Date.Parse("2020-01-01", timezone: "+15:00"));
    }
    [Fact]
    public void DateCreationPreservesMicrosecondsOffsetsAndImmutableReceivers()
    {
        var text = new Stringable("2020-01-01 12:34:56.123456 +03:30");
        var parsed = text.ToDate("!Y-m-d H:i:s.u P");
        Assert.Equal(TimeSpan.FromHours(3.5), parsed.Offset); Assert.Equal(1234560, parsed.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal("2020-01-01 12:34:56.123456 +03:30", text.Value());
        Assert.Null(new UriValue("/?empty=").Query().Date("empty", timezone: "Invalid/Zone"));
        Assert.Null(new UriValue().Query().Date("missing"));
        Assert.Throws<FormatException>(() => new Stringable(new byte[] { 0xff }.AsSpan()).ToDate());
    }
}
