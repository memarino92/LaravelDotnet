namespace LaravelDotnet.Database.Eloquent;

/// <summary>A custom cast that can adjust its domain value before an atomic database write.</summary>
public interface IDeviableAttributeCast : IAttributeCast
{
    object? Increment(Model model, string key, object? amount, IReadOnlyDictionary<string, object?> attributes);
    object? Decrement(Model model, string key, object? amount, IReadOnlyDictionary<string, object?> attributes);
}
