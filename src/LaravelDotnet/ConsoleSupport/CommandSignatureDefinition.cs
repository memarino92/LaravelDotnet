namespace LaravelDotnet.ConsoleSupport;

public sealed class CommandSignatureDefinition
{
    internal CommandSignatureDefinition(string name, IEnumerable<CommandArgumentDefinition> arguments, IEnumerable<CommandOptionDefinition> options)
    { Name = name; Arguments = Array.AsReadOnly(arguments.ToArray()); Options = Array.AsReadOnly(options.ToArray()); }
    public string Name { get; }
    public IReadOnlyList<CommandArgumentDefinition> Arguments { get; }
    public IReadOnlyList<CommandOptionDefinition> Options { get; }
}

public sealed class CommandArgumentDefinition
{
    internal CommandArgumentDefinition(string name, bool required, bool array, string description, object? value = null)
    {
        Name = name; IsRequired = required; IsArray = array; Description = description;
        DefaultValue = array ? Array.AsReadOnly(value is IEnumerable<string> values ? values.ToArray() : []) : value;
    }
    public string Name { get; }
    public bool IsRequired { get; }
    public bool IsArray { get; }
    public string Description { get; }
    public object? DefaultValue { get; }
}

public sealed class CommandOptionDefinition
{
    internal CommandOptionDefinition(string name, string? shortcut, bool acceptsValue, bool array, string description, object? value = null)
    {
        Name = name; Shortcut = shortcut; AcceptsValue = acceptsValue; IsArray = array; Description = description;
        DefaultValue = array ? Array.AsReadOnly(value is IEnumerable<string> values ? values.ToArray() : []) : acceptsValue ? value : false;
    }
    public string Name { get; }
    public string? Shortcut { get; }
    public bool AcceptsValue { get; }
    public bool IsValueRequired => false;
    public bool IsValueOptional => AcceptsValue;
    public bool IsArray { get; }
    public bool IsNegatable => false;
    public string Description { get; }
    public object? DefaultValue { get; }
}
