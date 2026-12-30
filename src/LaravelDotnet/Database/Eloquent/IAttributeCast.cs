namespace LaravelDotnet.Database.Eloquent;

public interface IAttributeCast
{
    object? Get(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes);
    object? Set(Model model, string key, object? value, IReadOnlyDictionary<string, object?> attributes);
}
