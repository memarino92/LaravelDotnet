using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    public DateTimeOffset? Date(string key, string? format = null, object? timezone = null) => DataTemporal.Date(Input(key), format, timezone);
    public CalendarInterval? Interval(string key, object? unit = null) => DataTemporal.Interval(Input(key), unit);
}
