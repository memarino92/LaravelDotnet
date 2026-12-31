namespace LaravelDotnet.Support;

public partial class Stringable
{
    private bool MatchPatterns(object? patterns)
    {
        if (patterns is System.Collections.IEnumerable sequence and not string)
        {
            foreach (var entry in Arr.IterableEntries(sequence))
                if (PhpRegex.IsMatch(Str.StringValue(entry.Value), value)) return true;
            return false;
        }
        return PhpRegex.IsMatch(Str.StringValue(patterns), value);
    }

    private Stringable Select(bool condition, Func<Stringable, bool, Stringable?> callback,
        Func<Stringable, bool, Stringable?>? otherwise)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return this.When(condition, (text, resolved) => callback(text, (bool)resolved!),
            otherwise is null ? null : (text, resolved) => otherwise(text, (bool)resolved!));
    }

    private object SelectResult(bool condition, Func<Stringable, bool, object?> callback,
        Func<Stringable, bool, object?>? otherwise)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return this.WhenResult(condition, (text, resolved) => callback(text, (bool)resolved!),
            otherwise is null ? null : (text, resolved) => otherwise(text, (bool)resolved!));
    }

    private byte[] EncodePipe(Func<Stringable, object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return new Stringable(callback(this)).ToBytes();
    }
}
