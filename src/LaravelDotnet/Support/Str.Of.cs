namespace LaravelDotnet.Support;

public static partial class Str
{
    public static Stringable Of(object? value) => new(value);
}
