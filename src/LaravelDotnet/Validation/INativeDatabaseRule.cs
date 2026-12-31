namespace LaravelDotnet.Validation;

internal interface INativeDatabaseRule
{
    bool Unique { get; }
    string?[] Parameters { get; }
    INativeDatabaseRule Bind(string[] wildcardKeys);
    bool Passes(string[] path, object? value, Func<string, object?> readValue, Func<IPresenceVerifier?> resolveVerifier, bool wildcard, Func<object, string>? stringValue);
}
