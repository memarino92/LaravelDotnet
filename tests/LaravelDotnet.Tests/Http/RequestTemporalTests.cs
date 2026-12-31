using System.Globalization;
using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using LaravelDotnet.Support;
using LaravelDotnet.Http;
using LaravelDotnet.Tests.Support;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public sealed class RequestTemporalTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-temporal.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetProperty("source").GetString()!, fixture.RootElement.GetProperty("now").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void TemporalAccessMatchesPinnedLaravel(int index, string source, string now, string json)
    {
        Assert.True(index >= 0); using var fixture = JsonDocument.Parse(json);
        var previous = Date.SetTimeProvider(new FixedClock(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));
        var instances = new Dictionary<int, RequestInput>();
        try
        {
            foreach (var step in fixture.RootElement.GetProperty("events").EnumerateArray())
            {
                var id = step.GetProperty("id").GetInt32();
                if (step.GetProperty("op").GetString() == "new-request")
                { instances[id] = new RequestInput((Dictionary<string, object?>)UriValueTests.Decode(step.GetProperty("attributes"))!, new(StringComparer.Ordinal), new(StringComparer.Ordinal), true, new Dictionary<string, object?>()); continue; }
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
    [Theory]
    [InlineData("application/json", "{\"nested\":{\"date\":-1.5,\"duration\":\"P1Y2M\",\"minutes\":90},\"empty\":null}")]
    [InlineData("application/x-www-form-urlencoded", "nested[date]=-1.5&nested[duration]=P1Y2M&nested[minutes]=90&empty=")]
    public async Task ParsedBodyFieldsTakePrecedenceOverQueryDates(string contentType, string body)
    {
        var context = new DefaultHttpContext(); var request = context.Request;
        request.Method = "POST"; request.ContentType = contentType;
        request.QueryString = new QueryString("?nested[date]=2020-01-01&empty=2020-01-01&queryDate=2020-01-02");
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(-1.5), input.Date("nested.date"));
        Assert.Equal(1, input.Interval("nested.duration")!.Years);
        Assert.Equal(90, input.Interval("nested.minutes", IntervalUnit.Minute)!.Minutes);
        Assert.Null(input.Date("empty", timezone: "Invalid/Zone"));
        Assert.Equal(2, input.Date("queryDate")!.Value.Day);
        Assert.Null(input.Interval("missing"));
        Assert.Equal(0, request.Body.Position);
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
