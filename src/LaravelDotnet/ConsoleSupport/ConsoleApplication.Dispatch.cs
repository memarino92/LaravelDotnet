using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private readonly record struct DispatchOptions(bool Help, bool Version, bool SuppressOutput)
    {
        internal static DispatchOptions FromTokens(IReadOnlyList<string> tokens)
        {
            if (tokens.Any(token => token is null)) throw new ArgumentException("Command tokens cannot contain null.", nameof(tokens));
            bool Has(params string[] options)
            {
                foreach (var token in tokens)
                {
                    if (token == "--") break;
                    foreach (var option in options)
                        if (token == option || token.StartsWith(option.StartsWith("--", StringComparison.Ordinal) ? option + "=" : option, StringComparison.Ordinal)) return true;
                }
                return false;
            }
            return new(Has("--help", "-h"), Has("--version", "-V"), Has("--silent", "--quiet", "-q"));
        }
        internal static DispatchOptions FromValues(string name, IReadOnlyDictionary<string, object?> parameters)
        {
            bool Has(params string[] options)
            {
                if (name == "--") return false;
                if (options.Any(option => Arr.ValuesEqual(name, option, strict: false))) return true;
                foreach (var pair in parameters)
                {
                    var value = Arr.TryNumericKey(pair.Key, out _) ? pair.Value : pair.Key;
                    if (value is "--") break;
                    if (options.Any(option => Arr.ValuesEqual(value, option, strict: false))) return true;
                }
                return false;
            }
            return new(Has("--help", "-h"), Has("--version", "-V"), Has("--silent", "--quiet", "-q"));
        }
    }
}
