using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    /// <summary>Overrides SHELL_VERBOSITY for this application; null reads the environment at invocation time.</summary>
    public int? ShellVerbosity { get; set; }

    private int ReadShellVerbosity()
    {
        if (ShellVerbosity is { } configured) return configured;
        var prefix = PhpNumber.NumericPrefix().Match(Environment.GetEnvironmentVariable("SHELL_VERBOSITY") ?? "");
        if (!prefix.Success || !double.TryParse(prefix.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)) return 0;
        var integer = Math.Truncate(number);
        return integer is >= -2 and <= 3 ? (int)integer : 0;
    }

    private readonly record struct DispatchOptions(bool Help, bool Version, ConsoleVerbosity? Verbosity, bool NoInteraction, bool? Decorated)
    {
        private static ConsoleVerbosity? Level(Func<string[], bool> has, Func<object?> verbose) =>
            has(["--silent"]) ? ConsoleVerbosity.Silent : has(["--quiet", "-q"]) ? ConsoleVerbosity.Quiet :
            has(["-vvv", "--verbose=3"]) || verbose() is 3 or 3L ? ConsoleVerbosity.Debug :
            has(["-vv", "--verbose=2"]) || verbose() is 2 or 2L ? ConsoleVerbosity.VeryVerbose :
            has(["-v", "--verbose=1", "--verbose"]) || Arr.Truthy(verbose()) ? ConsoleVerbosity.Verbose : null;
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
            object? Verbose()
            {
                for (var i = 0; i < tokens.Count; i++)
                {
                    if (tokens[i] == "--") break;
                    if (tokens[i] == "--verbose") return i + 1 < tokens.Count ? tokens[i + 1] : null;
                    if (tokens[i].StartsWith("--verbose=", StringComparison.Ordinal)) return tokens[i][10..];
                }
                return false;
            }
            return new(Has("--help", "-h"), Has("--version", "-V"), Level(Has, Verbose), Has("--no-interaction", "-n"), Has("--ansi") ? true : Has("--no-ansi") ? false : null);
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
            object? Verbose()
            {
                if (name == "--") return false;
                if (Arr.ValuesEqual(name, "--verbose", strict: false)) return true;
                foreach (var pair in parameters)
                {
                    if (pair.Key == "--" || Arr.TryNumericKey(pair.Key, out _) && pair.Value is "--") return false;
                    if (Arr.TryNumericKey(pair.Key, out _)) { if (Arr.ValuesEqual(pair.Value, "--verbose", strict: false)) return true; }
                    else if (pair.Key == "--verbose") return pair.Value;
                }
                return false;
            }
            return new(Has("--help", "-h"), Has("--version", "-V"), Level(Has, Verbose), Has("--no-interaction", "-n"), Has("--ansi") ? true : Has("--no-ansi") ? false : null);
        }
    }
}
