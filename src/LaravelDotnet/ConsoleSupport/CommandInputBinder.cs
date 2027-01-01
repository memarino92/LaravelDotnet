using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public enum CommandInputError { InvalidDefinition, InvalidOption, UnexpectedArgument }

public sealed class CommandInputException(CommandInputError error, string message) : ArgumentException(message)
{
    public CommandInputError Error { get; } = error;
}

/// <summary>Binds the selected command's tokens, excluding the executable and command name.</summary>
public static class CommandInputBinder
{
    public static CommandInput BindValues(string signature, IReadOnlyDictionary<string, object?> values) => BindValues(CommandSignatureParser.Parse(signature), values);

    /// <summary>Binds named arguments, prefixed option keys and numeric positional keys without stringifying values.</summary>
    public static CommandInput BindValues(CommandSignatureDefinition definition, IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(definition); ArgumentNullException.ThrowIfNull(values);
        var (arguments, options, shortcuts) = ValidateDefinition(definition);
        var givenArguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        var givenOptions = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, supplied) in values)
        {
            if (key == "--") break;
            var positional = Arr.TryNumericKey(key, out var position);
            if (!positional && key.StartsWith('-'))
            {
                var longName = key.StartsWith("--", StringComparison.Ordinal);
                var name = key[(longName ? 2 : 1)..];
                var known = (longName ? options : shortcuts).TryGetValue(name, out var option);
                if (!known) BadOption($"The \"{key}\" option does not exist.");
                var value = supplied;
                if (value is null)
                {
                    if (option!.IsValueRequired) BadOption($"The \"--{option.Name}\" option requires a value.");
                    if (!option.IsValueOptional) value = true;
                }
                givenOptions[option!.Name] = value;
                continue;
            }
            if (positional && supplied is "--") continue;
            var argument = positional ? definition.Arguments.FirstOrDefault(argument => argument.IsArray || !givenArguments.ContainsKey(argument.Name)) : arguments.GetValueOrDefault(key);
            if (argument is null)
            {
                if (positional && position >= 0 && position < definition.Arguments.Count) continue;
                throw new CommandInputException(CommandInputError.UnexpectedArgument, $"The \"{key}\" argument does not exist.");
            }
            if (positional && argument.IsArray)
            {
                var current = givenArguments.GetValueOrDefault(argument.Name);
                if (current is not null && !Arr.Accessible(current)) throw new ArgumentException("Cannot append positional values to a non-array argument.");
                var array = new ValidatedInput(current is null ? [] : Arr.Entries(current));
                givenArguments[argument.Name] = array.Append(supplied).All();
            }
            else givenArguments[argument.Name] = supplied;
        }
        ValidateRequired(definition, givenArguments);
        return CreateInput(arguments, options, givenArguments, givenOptions);
    }

    public static CommandInput Bind(string signature, IEnumerable<string> tokens) => Bind(CommandSignatureParser.Parse(signature), tokens);

    public static CommandInput Bind(CommandSignatureDefinition definition, IEnumerable<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(tokens);
        var (arguments, options, shortcuts) = ValidateDefinition(definition);
        var previous = definition.Arguments.LastOrDefault();
        var argv = tokens.ToArray();
        if (argv.Any(token => token is null)) throw new ArgumentException("Command tokens cannot contain null.", nameof(tokens));
        var givenArguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        var givenOptions = new Dictionary<string, object?>(StringComparer.Ordinal);
        var parseOptions = true;
        for (var index = 0; index < argv.Length; index++)
        {
            var token = argv[index];
            if (parseOptions && token == "--") { parseOptions = false; continue; }
            if (parseOptions && token.StartsWith("--", StringComparison.Ordinal))
            {
                var name = token[2..]; var separator = name.IndexOf('=');
                var value = separator < 0 ? null : name[(separator + 1)..];
                if (separator >= 0) name = name[..separator];
                if (!options.TryGetValue(name, out var option)) BadOption($"The \"--{name}\" option does not exist.");
                Add(option!, value, ref index);
            }
            else if (parseOptions && token.Length > 1 && token[0] == '-')
            {
                var names = token[1..];
                for (var offset = 0; offset < names.Length; offset++)
                {
                    var name = names[offset].ToString();
                    shortcuts.TryGetValue(name, out var option);
                    if (names[offset] > 127 || option is null) BadOption($"The \"-{System.Text.Rune.GetRuneAt(names, offset)}\" option does not exist.");
                    var value = option!.AcceptsValue && offset + 1 < names.Length ? names[(offset + 1)..] : null;
                    Add(option, value, ref index);
                    if (option.AcceptsValue) break;
                }
            }
            else
            {
                var count = givenArguments.Count;
                if (count < definition.Arguments.Count)
                {
                    var argument = definition.Arguments[count];
                    givenArguments[argument.Name] = argument.IsArray ? new List<object?> { token } : token;
                }
                else if (previous?.IsArray == true) ((List<object?>)givenArguments[previous.Name]!).Add(token);
                else
                {
                    var names = arguments.Keys.ToList();
                    var command = names.FirstOrDefault() == "command" ? givenArguments["command"] as string : null;
                    if (names.FirstOrDefault() == "command") names.RemoveAt(0);
                    var message = names.Count > 0
                        ? $"Too many arguments{(!Arr.Truthy(command) ? "" : $" to \"{command}\" command")}, expected arguments \"{string.Join("\" \"", names)}\"."
                        : !Arr.Truthy(command) ? $"No arguments expected, got \"{token}\"." : $"No arguments expected for \"{command}\" command, got \"{token}\".";
                    throw new CommandInputException(CommandInputError.UnexpectedArgument, message);
                }
            }
        }
        ValidateRequired(definition, givenArguments);
        return CreateInput(arguments, options, givenArguments, givenOptions);

        void Add(CommandOptionDefinition option, string? value, ref int index)
        {
            if (value is not null && !option.AcceptsValue) BadOption($"The \"--{option.Name}\" option does not accept a value.");
            if (value is null && option.AcceptsValue && index + 1 < argv.Length && !argv[index + 1].StartsWith('-')) value = argv[++index];
            if (value is null && option.IsValueRequired) BadOption($"The \"--{option.Name}\" option requires a value.");
            if (option.IsArray)
            {
                if (!givenOptions.TryGetValue(option.Name, out var values)) givenOptions[option.Name] = values = new List<object?>();
                ((List<object?>)values!).Add(value);
            }
            else givenOptions[option.Name] = option.AcceptsValue ? value : true;
        }
    }

    private static (Dictionary<string, CommandArgumentDefinition> Arguments, Dictionary<string, CommandOptionDefinition> Options, Dictionary<string, CommandOptionDefinition> Shortcuts) ValidateDefinition(CommandSignatureDefinition definition)
    {
        var arguments = new Dictionary<string, CommandArgumentDefinition>(StringComparer.Ordinal);
        CommandArgumentDefinition? previous = null;
        foreach (var argument in definition.Arguments)
        {
            if (arguments.ContainsKey(argument.Name)) Invalid($"An argument with name \"{argument.Name}\" already exists.");
            if (previous?.IsArray == true) Invalid($"Cannot add a required argument \"{argument.Name}\" after an array argument \"{previous.Name}\".");
            if (argument.IsRequired && previous is { IsRequired: false }) Invalid($"Cannot add a required argument \"{argument.Name}\" after an optional one \"{previous.Name}\".");
            arguments.Add(argument.Name, argument);
            previous = argument;
        }
        var options = new Dictionary<string, CommandOptionDefinition>(StringComparer.Ordinal);
        var shortcuts = new Dictionary<string, CommandOptionDefinition>(StringComparer.Ordinal);
        foreach (var option in definition.Options)
        {
            if (options.TryGetValue(option.Name, out var existing) && !Equal(existing, option)) Invalid($"An option named \"{option.Name}\" already exists.");
            foreach (var shortcut in option.Shortcut?.Split('|') ?? [])
            {
                if (shortcuts.TryGetValue(shortcut, out existing) && !Equal(existing, option)) Invalid($"An option with shortcut \"{shortcut}\" already exists.");
                shortcuts[shortcut] = option;
            }
            options[option.Name] = option;
        }
        return (arguments, options, shortcuts);
    }

    private static Dictionary<string, object?> Merge(IEnumerable<KeyValuePair<string, object?>> defaults, Dictionary<string, object?> given) =>
        Arr.Collapse(new object[] { defaults.ToDictionary(), given });
    private static CommandInput CreateInput(Dictionary<string, CommandArgumentDefinition> arguments, Dictionary<string, CommandOptionDefinition> options,
        Dictionary<string, object?> givenArguments, Dictionary<string, object?> givenOptions)
    {
        var argumentDefaults = arguments.ToDictionary(pair => pair.Key, pair => pair.Value.DefaultValue);
        var optionDefaults = options.ToDictionary(pair => pair.Key, pair => pair.Value.DefaultValue);
        var argumentValues = Merge(argumentDefaults, givenArguments); var optionValues = Merge(optionDefaults, givenOptions);
        foreach (var pair in givenArguments) argumentDefaults[pair.Key] = pair.Value;
        foreach (var pair in givenOptions) optionDefaults[pair.Key] = pair.Value;
        return new CommandInput(argumentValues, optionValues, argumentDefaults, optionDefaults);
    }
    private static void ValidateRequired(CommandSignatureDefinition definition, Dictionary<string, object?> givenArguments)
    {
        var missing = definition.Arguments.Where(argument => argument.IsRequired && !givenArguments.ContainsKey(argument.Name)).Select(argument => argument.Name).ToArray();
        if (missing.Length > 0) BadOption($"Not enough arguments (missing: \"{string.Join(", ", missing)}\").");
    }
    private static bool Equal(CommandOptionDefinition first, CommandOptionDefinition second) =>
        first.Name == second.Name && first.Shortcut == second.Shortcut && first.AcceptsValue == second.AcceptsValue && first.IsValueRequired == second.IsValueRequired && first.IsArray == second.IsArray &&
        Arr.ValuesEqual(first.DefaultValue, second.DefaultValue, true);
    private static void Invalid(string message) => throw new CommandInputException(CommandInputError.InvalidDefinition, message);
    private static void BadOption(string message) => throw new CommandInputException(CommandInputError.InvalidOption, message);
}
