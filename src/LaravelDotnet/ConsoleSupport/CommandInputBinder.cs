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
    public static CommandInput Bind(string signature, IEnumerable<string> tokens) => Bind(CommandSignatureParser.Parse(signature), tokens);

    public static CommandInput Bind(CommandSignatureDefinition definition, IEnumerable<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(tokens);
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
        var missing = definition.Arguments.Where(argument => argument.IsRequired && !givenArguments.ContainsKey(argument.Name)).Select(argument => argument.Name).ToArray();
        if (missing.Length > 0) BadOption($"Not enough arguments (missing: \"{string.Join(", ", missing)}\").");
        return new CommandInput(Merge(arguments.Select(pair => KeyValuePair.Create(pair.Key, pair.Value.DefaultValue)), givenArguments),
            Merge(options.Select(pair => KeyValuePair.Create(pair.Key, pair.Value.DefaultValue)), givenOptions));

        void Add(CommandOptionDefinition option, string? value, ref int index)
        {
            if (value is not null && !option.AcceptsValue) BadOption($"The \"--{option.Name}\" option does not accept a value.");
            if (value is null && option.AcceptsValue && index + 1 < argv.Length && !argv[index + 1].StartsWith('-')) value = argv[++index];
            if (option.IsArray)
            {
                if (!givenOptions.TryGetValue(option.Name, out var values)) givenOptions[option.Name] = values = new List<object?>();
                ((List<object?>)values!).Add(value);
            }
            else givenOptions[option.Name] = option.AcceptsValue ? value : true;
        }
    }

    private static Dictionary<string, object?> Merge(IEnumerable<KeyValuePair<string, object?>> defaults, Dictionary<string, object?> given) =>
        Arr.Collapse(new object[] { defaults.ToDictionary(), given });
    private static bool Equal(CommandOptionDefinition first, CommandOptionDefinition second) =>
        first.Name == second.Name && first.Shortcut == second.Shortcut && first.AcceptsValue == second.AcceptsValue && first.IsArray == second.IsArray &&
        (first.IsArray ? ((IEnumerable<string>)first.DefaultValue!).SequenceEqual((IEnumerable<string>)second.DefaultValue!) : Equals(first.DefaultValue, second.DefaultValue));
    private static void Invalid(string message) => throw new CommandInputException(CommandInputError.InvalidDefinition, message);
    private static void BadOption(string message) => throw new CommandInputException(CommandInputError.InvalidOption, message);
}
