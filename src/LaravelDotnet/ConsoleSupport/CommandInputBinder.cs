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
    public static CommandInput BindValues(CommandSignatureDefinition definition, IReadOnlyDictionary<string, object?> values) => BindValues(definition, values, true);
    internal static CommandInput BindValues(CommandSignatureDefinition definition, IReadOnlyDictionary<string, object?> values, bool validateRequired, bool ignoreErrors = false, bool ignoreExtraArguments = false)
    {
        ArgumentNullException.ThrowIfNull(definition); ArgumentNullException.ThrowIfNull(values);
        var (arguments, options, shortcuts) = ValidateDefinition(definition);
        var givenArguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        var givenOptions = new Dictionary<string, object?>(StringComparer.Ordinal);
        var entries = values.ToArray(); string[] unparsed = [];
        for (var index = 0; index < entries.Length; index++)
        {
            var (key, supplied) = entries[index];
            try
            {
                if (key == "--") break;
                var positional = Arr.TryNumericKey(key, out var position);
                if (!positional && key.StartsWith('-'))
                {
                    var longName = key.StartsWith("--", StringComparison.Ordinal);
                    var name = key[(longName ? 2 : 1)..];
                    var known = (longName ? options : shortcuts).TryGetValue(name, out var option);
                    if (!known && longName && Negation(options, name) is { } negated)
                    { givenOptions[negated.Name] = false; continue; }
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
                if (positional && supplied is "--")
                {
                    if (ignoreExtraArguments) { unparsed = Unparse(entries[index..], options, shortcuts); break; }
                    continue;
                }
                var argument = positional ? definition.Arguments.FirstOrDefault(argument => argument.IsArray || !givenArguments.ContainsKey(argument.Name)) : arguments.GetValueOrDefault(key);
                if (argument is null)
                {
                    if (ignoreExtraArguments) { unparsed = Unparse(entries[index..], options, shortcuts); break; }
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
            catch (CommandInputException failure) when (ignoreErrors && failure.Error != CommandInputError.InvalidDefinition) { break; }
        }
        if (validateRequired) ValidateRequired(definition, givenArguments);
        return CreateInput(arguments, options, givenArguments, givenOptions, unparsed);
    }

    public static CommandInput Bind(string signature, IEnumerable<string> tokens) => Bind(CommandSignatureParser.Parse(signature), tokens);

    public static CommandInput Bind(CommandSignatureDefinition definition, IEnumerable<string> tokens) => Bind(definition, tokens, true);
    internal static CommandInput Bind(CommandSignatureDefinition definition, IEnumerable<string> tokens, bool validateRequired, bool ignoreErrors = false, bool ignoreExtraArguments = false, bool stopOnError = false)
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
        string[] unparsed = [];
        for (var index = 0; index < argv.Length; index++)
        {
            try
            {
                var token = argv[index];
                if (parseOptions && token == "--") { parseOptions = false; continue; }
                if (parseOptions && token.StartsWith("--", StringComparison.Ordinal))
                {
                    var name = token[2..]; var separator = name.IndexOf('=');
                    var value = separator < 0 ? null : name[(separator + 1)..];
                    if (separator >= 0) name = name[..separator];
                    if (!options.TryGetValue(name, out var option))
                    {
                        if (Negation(options, name) is { } negated)
                        {
                            if (value is not null) BadOption($"The \"--{name}\" option does not accept a value.");
                            givenOptions[negated.Name] = false; continue;
                        }
                        BadOption($"The \"--{name}\" option does not exist.");
                    }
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
                        if (ignoreExtraArguments) { unparsed = argv[index..]; break; }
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
            catch (CommandInputException failure) when (ignoreErrors && failure.Error != CommandInputError.InvalidDefinition)
            { if (stopOnError) { unparsed = argv[(index + 1)..]; break; } }
        }
        if (validateRequired) ValidateRequired(definition, givenArguments);
        return CreateInput(arguments, options, givenArguments, givenOptions, unparsed);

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
        var negations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in definition.Options)
        {
            if (options.TryGetValue(option.Name, out var existing) && !Equal(existing, option)) Invalid($"An option named \"{option.Name}\" already exists.");
            if (negations.Contains(option.Name)) Invalid($"An option named \"{option.Name}\" already exists.");
            foreach (var shortcut in option.Shortcut?.Split('|') ?? [])
            {
                if (shortcuts.TryGetValue(shortcut, out existing) && !Equal(existing, option)) Invalid($"An option with shortcut \"{shortcut}\" already exists.");
                shortcuts[shortcut] = option;
            }
            if (option.IsNegatable)
            {
                var name = "no-" + option.Name;
                if (options.ContainsKey(name)) Invalid($"An option named \"{name}\" already exists.");
                negations.Add(name);
            }
            options[option.Name] = option;
        }
        return (arguments, options, shortcuts);
    }

    private static string[] Unparse(KeyValuePair<string, object?>[] entries, Dictionary<string, CommandOptionDefinition> options, Dictionary<string, CommandOptionDefinition> shortcuts)
    {
        var tokens = new List<string>(); var arguments = new List<string>(); var escaped = false;
        foreach (var (key, value) in entries)
        {
            var positional = Arr.TryNumericKey(key, out _);
            var values = Arr.Accessible(value) ? Arr.Entries(value!).Select(pair => pair.Value) : new[] { value };
            if (!positional && key.StartsWith('-'))
            {
                var shortForm = !key.StartsWith("--", StringComparison.Ordinal);
                var option = (shortForm ? shortcuts : options).GetValueOrDefault(key[(shortForm ? 1 : 2)..]);
                foreach (var item in values)
                {
                    if (option?.IsNegatable == true) tokens.Add("--" + (Arr.Truthy(item) ? "" : "no-") + option.Name);
                    else if (option is { AcceptsValue: false }) { if (Arr.Truthy(item)) tokens.Add(key); }
                    else if (item is null or true) tokens.Add(key);
                    else if (item is not false)
                    {
                        var text = DataString.Read(item, strict: false) ?? "";
                        if (shortForm) { tokens.Add(key); tokens.Add(text); } else tokens.Add(key + "=" + text);
                    }
                }
                continue;
            }
            if (key == "--" || value is "--") { escaped = true; continue; }
            escaped |= !positional;
            foreach (var item in values) (escaped ? arguments : tokens).Add(DataString.Read(item, strict: false) ?? "");
        }
        if (escaped) { tokens.Add("--"); tokens.AddRange(arguments); }
        return tokens.ToArray();
    }
    internal static CommandInput NormalizeCommand(CommandInput input, string name)
    {
        var definition = input.BoundDefinition;
        if (definition is null || !definition.Arguments.Any(argument => argument.Name == "command") || name.Length == 0) return input;
        input.TryArgument("command", out var current); if (current is string text && text == name) return input;
        var (arguments, options, _) = ValidateDefinition(definition);
        var givenArguments = arguments.Keys.Where(key => input.SuppliedArguments?.Contains(key) == true).ToDictionary(key => key, key => { input.TryArgument(key, out var value); return value; });
        var givenOptions = options.Keys.Where(key => input.SuppliedOptions?.Contains(key) == true).ToDictionary(key => key, key => { input.TryOption(key, out var value); return value; });
        givenArguments["command"] = name;
        var normalized = CreateInput(arguments, options, givenArguments, givenOptions, input.UnparsedTokens);
        normalized.IsInteractive = input.IsInteractive;
        return normalized;
    }

    private static Dictionary<string, object?> Merge(IEnumerable<KeyValuePair<string, object?>> defaults, Dictionary<string, object?> given) =>
        Arr.Collapse(new object[] { defaults.ToDictionary(), given });
    private static CommandInput CreateInput(Dictionary<string, CommandArgumentDefinition> arguments, Dictionary<string, CommandOptionDefinition> options,
        Dictionary<string, object?> givenArguments, Dictionary<string, object?> givenOptions, IReadOnlyList<string>? unparsed = null)
    {
        var argumentDefaults = arguments.ToDictionary(pair => pair.Key, pair => pair.Value.DefaultValue);
        var optionDefaults = options.ToDictionary(pair => pair.Key, pair => pair.Value.DefaultValue);
        var argumentValues = Merge(argumentDefaults, givenArguments); var optionValues = Merge(optionDefaults, givenOptions);
        foreach (var pair in givenArguments) argumentDefaults[pair.Key] = pair.Value;
        foreach (var pair in givenOptions) optionDefaults[pair.Key] = pair.Value;
        foreach (var option in options.Values.Where(option => option.IsNegatable))
        {
            var value = optionDefaults[option.Name];
            optionDefaults["no-" + option.Name] = value is null ? null : !Arr.Truthy(value);
        }
        return new CommandInput(argumentValues, optionValues, argumentDefaults, optionDefaults)
        {
            BoundDefinition = new CommandSignatureDefinition("", arguments.Values, options.Values),
            SuppliedArguments = givenArguments.Keys.ToHashSet(StringComparer.Ordinal),
            SuppliedOptions = givenOptions.Keys.ToHashSet(StringComparer.Ordinal),
            UnparsedTokens = Array.AsReadOnly(unparsed?.ToArray() ?? [])
        };
    }
    internal static void Validate(CommandInput input, CommandSignatureDefinition fallback)
    {
        var definition = input.BoundDefinition ?? fallback;
        var arguments = definition.Arguments.Where(argument => input.SuppliedArguments?.Contains(argument.Name) ?? input.TryArgument(argument.Name, out _))
            .ToDictionary(argument => argument.Name, argument => { input.TryArgument(argument.Name, out var value); return value; });
        ValidateRequired(definition, arguments);
    }
    private static void ValidateRequired(CommandSignatureDefinition definition, Dictionary<string, object?> givenArguments)
    {
        var missing = definition.Arguments.Where(argument => argument.IsRequired && !givenArguments.ContainsKey(argument.Name)).Select(argument => argument.Name).ToArray();
        if (missing.Length > 0) BadOption($"Not enough arguments (missing: \"{string.Join(", ", missing)}\").");
    }
    private static bool Equal(CommandOptionDefinition first, CommandOptionDefinition second) =>
        first.Name == second.Name && first.Shortcut == second.Shortcut && first.AcceptsValue == second.AcceptsValue && first.IsValueRequired == second.IsValueRequired && first.IsArray == second.IsArray && first.IsNegatable == second.IsNegatable &&
        Arr.ValuesEqual(first.DefaultValue, second.DefaultValue, true);
    private static void Invalid(string message) => throw new CommandInputException(CommandInputError.InvalidDefinition, message);
    private static void BadOption(string message) => throw new CommandInputException(CommandInputError.InvalidOption, message);
    private static CommandOptionDefinition? Negation(Dictionary<string, CommandOptionDefinition> options, string name) =>
        name.StartsWith("no-", StringComparison.Ordinal) && options.TryGetValue(name[3..], out var option) && option.IsNegatable ? option : null;
}
