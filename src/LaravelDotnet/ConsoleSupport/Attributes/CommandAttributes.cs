namespace LaravelDotnet.ConsoleSupport.Attributes;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SignatureAttribute(string signature) : Attribute
{
    public string Signature { get; } = signature;
    public string[]? Aliases { get; set; }
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AliasesAttribute(params string[] aliases) : Attribute
{
    public IReadOnlyList<string> Aliases { get; } = Array.AsReadOnly(aliases.ToArray());
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HiddenAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HelpAttribute(string help) : Attribute
{
    public string Help { get; } = help;
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DescriptionAttribute(string description) : Attribute
{
    public string Description { get; } = description;
}

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class UsageAttribute(string usage) : Attribute
{
    public string Usage { get; } = usage;
}
