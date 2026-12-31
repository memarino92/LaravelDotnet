using System.Collections.ObjectModel;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>A read-only rule map and wildcard associations produced by Rule.Compile.</summary>
public sealed class CompiledValidationRules
{
    internal CompiledValidationRules(NativeCompiledRules plan)
    {
        Rules = new ReadOnlyDictionary<string, IReadOnlyList<object?>>(plan.Rules.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<object?>)System.Array.AsReadOnly(pair.Value.Select(Arr.Copy).ToArray()), StringComparer.Ordinal));
        ImplicitAttributes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(plan.ImplicitAttributes.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<string>)System.Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal));
    }
    public IReadOnlyDictionary<string, IReadOnlyList<object?>> Rules { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ImplicitAttributes { get; }
}
