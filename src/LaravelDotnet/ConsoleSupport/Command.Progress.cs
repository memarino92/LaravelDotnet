namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public void WithProgressBar(int totalSteps, Action<ConsoleProgressBar> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        using var bar = new ConsoleProgressBar(GetOutput(), totalSteps); bar.Start(); callback(bar); bar.Finish();
    }
    public IEnumerable<T> WithProgressBar<T>(IEnumerable<T> values, Action<T, ConsoleProgressBar, int> callback)
    {
        ArgumentNullException.ThrowIfNull(values); ArgumentNullException.ThrowIfNull(callback);
        if(!ConsoleProgressBar.TryCount(values, out var count)) throw new ArgumentException("Progress callbacks require a countable collection.", nameof(values));
        using var bar = new ConsoleProgressBar(GetOutput(), count); bar.Start(); var key = 0;
        foreach(var value in values) { callback(value, bar, key++); bar.Advance(); }
        bar.Finish(); return values;
    }
    public IReadOnlyDictionary<TKey, TValue> WithProgressBar<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> values, Action<TValue, ConsoleProgressBar, TKey> callback) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(values); ArgumentNullException.ThrowIfNull(callback);
        using var bar = new ConsoleProgressBar(GetOutput(), values.Count); bar.Start();
        foreach(var (key, value) in values) { callback(value, bar, key); bar.Advance(); }
        bar.Finish(); return values;
    }
}
