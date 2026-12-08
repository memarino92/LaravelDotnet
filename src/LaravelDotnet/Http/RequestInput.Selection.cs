using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    private static readonly object Absent = new();

    public bool Has(params string[] keys) => keys.All(key => Arr.Has(combined, key));
    public bool HasAny(params string[] keys) => Arr.HasAny(combined, keys);
    public bool Missing(params string[] keys) => !Has(keys);

    public bool Filled(params string[] keys) => keys.All(key => !EmptyInput(key));
    public bool IsNotFilled(params string[] keys) => keys.All(EmptyInput);
    public bool AnyFilled(params string[] keys) => keys.Any(key => !EmptyInput(key));

    public Dictionary<string, object?> Only(params string[] keys)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var value = Input(key, Absent);
            if (!ReferenceEquals(value, Absent)) Arr.SetPath(result, key, value);
        }
        return result;
    }

    public Dictionary<string, object?> Except(params string[] keys) => Arr.Except(combined, keys);

    private bool EmptyInput(string key) => Input(key) switch
    {
        null => true,
        string text => text.AsSpan().Trim(" \t\n\r\0\v").IsEmpty,
        _ => false
    };
}
