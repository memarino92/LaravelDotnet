using System.Text.Json.Serialization;

namespace LaravelDotnet.Support;

public enum IntervalUnit
{
    [JsonStringEnumMemberName("microsecond")] Microsecond,
    [JsonStringEnumMemberName("millisecond")] Millisecond,
    [JsonStringEnumMemberName("second")] Second,
    [JsonStringEnumMemberName("minute")] Minute,
    [JsonStringEnumMemberName("hour")] Hour,
    [JsonStringEnumMemberName("day")] Day,
    [JsonStringEnumMemberName("week")] Week,
    [JsonStringEnumMemberName("month")] Month,
    [JsonStringEnumMemberName("quarter")] Quarter,
    [JsonStringEnumMemberName("year")] Year,
    [JsonStringEnumMemberName("decade")] Decade,
    [JsonStringEnumMemberName("century")] Century,
    [JsonStringEnumMemberName("millennium")] Millennium
}
