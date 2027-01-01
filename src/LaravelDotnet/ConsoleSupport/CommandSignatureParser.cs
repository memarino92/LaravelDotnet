using System.Text.RegularExpressions;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Parse Laravel's command signature syntax into immutable argument and option definitions.</summary>
public static class CommandSignatureParser
{
    private const string Space = @"[\x09-\x0D\x20]";
    private const RegexOptions Matching = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    private static readonly Regex Name = new(@"[^\x09-\x0D\x20]+", Matching);
    private static readonly Regex Tokens = new(@"\{" + Space + "*(.*?)" + Space + @"*\}", Matching);
    private static readonly Regex OptionPrefix = new(@"^-{2,}(.*)", Matching);
    private static readonly Regex Description = new(Space + "+:" + Space + "+", Matching);
    private static readonly Regex Shortcut = new(Space + @"*\|" + Space + "*", Matching);
    private static readonly Regex ArrayDefault = new(@"(.+)=\*(.+)", Matching);
    private static readonly Regex ScalarDefault = new(@"(.+)=(.+)", Matching);
    private static readonly Regex Commas = new("," + Space + "?", Matching);
    private static readonly Regex ShortcutSeparators = new(@"\|-?", Matching);

    public static CommandSignatureDefinition Parse(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var name = Name.Match(expression);
        if (!name.Success) throw new ArgumentException("Unable to determine command name from signature.");
        var arguments = new List<CommandArgumentDefinition>(); var options = new List<CommandOptionDefinition>();
        foreach (Match match in Tokens.Matches(expression))
        {
            var token = match.Groups[1].Value; var option = OptionPrefix.Match(token);
            if (option.Success) options.Add(ParseOption(option.Groups[1].Value));
            else arguments.Add(ParseArgument(token));
        }
        return new(name.Value, arguments, options);
    }

    private static (string Token, string Description) ExtractDescription(string token)
    {
        var parts = Description.Split(token.Trim(' ', '\t', '\n', '\r', '\0', '\v'), 2);
        return parts.Length == 2 ? (parts[0], parts[1]) : (token, "");
    }
    private static CommandArgumentDefinition ParseArgument(string expression)
    {
        var (token, description) = ExtractDescription(expression);
        if (token.EndsWith("?*", StringComparison.Ordinal)) return new(token.Trim('?', '*'), false, true, description);
        if (token.EndsWith('*')) return new(token.Trim('*'), true, true, description);
        if (token.EndsWith('?')) return new(token.Trim('?'), false, false, description);
        var array = ArrayDefault.Match(token);
        if (array.Success) return new(array.Groups[1].Value, false, true, description, Commas.Split(array.Groups[2].Value));
        var scalar = ScalarDefault.Match(token);
        return scalar.Success ? new(scalar.Groups[1].Value, false, false, description, scalar.Groups[2].Value) : new(token, true, false, description);
    }
    private static CommandOptionDefinition ParseOption(string expression)
    {
        var (token, description) = ExtractDescription(expression); var parts = Shortcut.Split(token, 2);
        var shortcut = parts.Length == 2 ? parts[0] : null; if (parts.Length == 2) token = parts[1];
        if (token.EndsWith('=')) return Option(token.Trim('='), shortcut, true, false, description);
        if (token.EndsWith("=*", StringComparison.Ordinal)) return Option(token.Trim('=', '*'), shortcut, true, true, description);
        var array = ArrayDefault.Match(token);
        if (array.Success) return Option(array.Groups[1].Value, shortcut, true, true, description, Commas.Split(array.Groups[2].Value));
        var scalar = ScalarDefault.Match(token);
        return scalar.Success ? Option(scalar.Groups[1].Value, shortcut, true, false, description, scalar.Groups[2].Value) : Option(token, shortcut, false, false, description);
    }
    private static CommandOptionDefinition Option(string name, string? shortcut, bool acceptsValue, bool array, string description, object? value = null)
    {
        if (name.StartsWith("--", StringComparison.Ordinal)) name = name[2..];
        if (name is "" or "0") throw new ArgumentException("An option name cannot be empty.");
        if (shortcut == "") shortcut = null;
        if (shortcut is not null)
        {
            shortcut = string.Join('|', ShortcutSeparators.Split(shortcut.TrimStart('-')).Where(part => part.Length > 0));
            if (shortcut.Length == 0) throw new ArgumentException("An option shortcut cannot be empty.");
        }
        return new(name, shortcut, acceptsValue, array, description, value);
    }
}
