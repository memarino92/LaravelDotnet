namespace LaravelDotnet.Support;

public partial class Stringable
{
    public DateTimeOffset ToDate(string? format = null, object? timezone = null) => Date.Parse(value.AsSpan(), format, timezone);
}
