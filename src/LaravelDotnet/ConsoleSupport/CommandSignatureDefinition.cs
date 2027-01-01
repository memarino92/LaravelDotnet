using System.Collections;
using System.Collections.ObjectModel;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed class CommandSignatureDefinition
{
    public CommandSignatureDefinition(string name, IEnumerable<CommandArgumentDefinition> arguments, IEnumerable<CommandOptionDefinition> options)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(arguments); ArgumentNullException.ThrowIfNull(options);
        Name = name; Arguments = Array.AsReadOnly(arguments.ToArray()); Options = Array.AsReadOnly(options.ToArray());
    }
    public string Name { get; }
    public IReadOnlyList<CommandArgumentDefinition> Arguments { get; }
    public IReadOnlyList<CommandOptionDefinition> Options { get; }
}

public sealed class CommandArgumentDefinition
{
    private readonly object? defaultValue;
    public CommandArgumentDefinition(string name, bool required = false, bool array = false, string description = "", object? value = null, IEnumerable<string>? suggestedValues = null, Action<CompletionInput, CompletionSuggestions>? completion = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (required && value is not null) throw new InvalidOperationException("Cannot set a default value except for InputArgument::OPTIONAL mode.");
        Name = name; IsRequired = required; IsArray = array; Description = description;
        defaultValue = CommandDefinitionDefaults.Snapshot(value, array, "argument");
        Suggestions = Array.AsReadOnly(suggestedValues?.ToArray() ?? []); Completion = completion;
    }
    public string Name { get; }
    public bool IsRequired { get; }
    public bool IsArray { get; }
    public string Description { get; }
    public object? DefaultValue => CommandDefinitionDefaults.Snapshot(defaultValue, IsArray, "argument");
    public IReadOnlyList<string> Suggestions { get; }
    public Action<CompletionInput, CompletionSuggestions>? Completion { get; }
    public void Complete(CompletionInput input, CompletionSuggestions suggestions) { suggestions.SuggestValues(Suggestions); Completion?.Invoke(input, suggestions); }
}

public sealed class CommandOptionDefinition
{
    private readonly object? defaultValue;
    public CommandOptionDefinition(string name, string? shortcut = null, bool acceptsValue = false, bool array = false, string description = "", object? value = null, bool valueRequired = false, bool negatable = false, bool hidden = false, IEnumerable<string>? suggestedValues = null, Action<CompletionInput, CompletionSuggestions>? completion = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.StartsWith("--", StringComparison.Ordinal)) name = name[2..];
        if (name is "" or "0") throw new ArgumentException("An option name cannot be empty.");
        if (shortcut == "") shortcut = null;
        if (shortcut is not null)
        {
            shortcut = string.Join('|', shortcut.TrimStart('-').Split('|').Select(part => part.StartsWith('-') ? part[1..] : part).Where(part => part.Length > 0));
            if (shortcut.Length == 0) throw new ArgumentException("An option shortcut cannot be empty.");
        }
        Name = name; Shortcut = shortcut; AcceptsValue = acceptsValue || valueRequired; IsArray = array; Description = description; IsValueRequired = valueRequired; IsNegatable = negatable;
        IsHidden = hidden;
        if (array && !AcceptsValue) throw new ArgumentException("Impossible to have an option mode VALUE_IS_ARRAY if the option does not accept a value.");
        if (negatable && AcceptsValue) throw new ArgumentException("Impossible to have an option mode VALUE_NEGATABLE if the option also accepts a value.");
        if (negatable && value is not null and not bool) throw new InvalidOperationException("A default value for a negatable option must be a boolean or null.");
        if (!AcceptsValue && !negatable && value is not null) throw new InvalidOperationException("Cannot set a default value when using InputOption::VALUE_NONE mode.");
        defaultValue = AcceptsValue || negatable ? CommandDefinitionDefaults.Snapshot(value, array, "option") : false;
        Suggestions = Array.AsReadOnly(suggestedValues?.ToArray() ?? []); Completion = completion;
        if (!AcceptsValue && (Suggestions.Count > 0 || Completion is not null)) throw new ArgumentException("Cannot set suggested values if the option does not accept a value.");
    }
    public string Name { get; }
    public string? Shortcut { get; }
    public bool AcceptsValue { get; }
    public bool IsValueRequired { get; }
    public bool IsValueOptional => AcceptsValue && !IsValueRequired;
    public bool IsArray { get; }
    public bool IsNegatable { get; }
    public bool IsHidden { get; }
    public string Description { get; }
    public object? DefaultValue => CommandDefinitionDefaults.Snapshot(defaultValue, IsArray, "option");
    public IReadOnlyList<string> Suggestions { get; }
    public Action<CompletionInput, CompletionSuggestions>? Completion { get; }
    public void Complete(CompletionInput input, CompletionSuggestions suggestions) { suggestions.SuggestValues(Suggestions); Completion?.Invoke(input, suggestions); }
}

internal static class CommandDefinitionDefaults
{
    internal static object? Snapshot(object? value, bool array, string kind)
    {
        if (!array) return Arr.Copy(value);
        if (value is null) return Array.AsReadOnly<string>([]);
        if (value is IEnumerable<string> strings) return Array.AsReadOnly(strings.ToArray());
        if (value is IEnumerable<KeyValuePair<string, object?>> map) return new ReadOnlyDictionary<string, object?>(new Fluent(map).ToDictionary());
        if (value is IEnumerable items && value is not string) return Array.AsReadOnly(items.Cast<object?>().Select(Arr.Copy).ToArray());
        throw new InvalidOperationException($"A default value for an array {kind} must be an array.");
    }
}
