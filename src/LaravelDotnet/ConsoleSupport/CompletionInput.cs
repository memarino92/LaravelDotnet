using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public enum CompletionType { ArgumentValue, OptionValue, OptionName, None }

/// <summary>Cursor-aware input that permits unfinished and unknown options.</summary>
public sealed class CompletionInput
{
    private readonly string[] tokens;
    private CompletionInput(string[] tokens, int currentIndex) { this.tokens = tokens; CurrentIndex = currentIndex; }
    public static CompletionInput FromTokens(IEnumerable<string> tokens, int currentIndex)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var values = tokens.ToArray();
        if (values.Any(value => value is null)) throw new ArgumentException("Completion tokens cannot contain null.", nameof(tokens));
        return new(values, currentIndex);
    }
    public IReadOnlyList<string> Tokens => Array.AsReadOnly(tokens);
    public int CurrentIndex { get; }
    public CompletionType Type { get; private set; } = CompletionType.None;
    public string? Name { get; private set; }
    public string Value { get; private set; } = "";
    public CommandInput Input { get; private set; } = new();
    public string? FirstArgument
    {
        get
        {
            var options = Input.BoundDefinition?.Options ?? [];
            for (var index = 1; index < tokens.Length; index++)
            {
                var token = tokens[index];
                if (token == "--") return index + 1 < tokens.Length ? tokens[index + 1] : null;
                if (token == "-" || !token.StartsWith('-')) return token;
                if (index + 1 >= tokens.Length || tokens[index + 1].StartsWith('-') || token.Contains('=', StringComparison.Ordinal)) continue;
                if (token.StartsWith("--", StringComparison.Ordinal))
                {
                    if (options.Any(option => option.Name == token[2..] && option.AcceptsValue)) index++;
                }
                else for (var offset = 1; offset < token.Length; offset++)
                    if (options.Any(option => option.Shortcut?.Split('|').Contains(token[offset].ToString(), StringComparer.Ordinal) == true && option.AcceptsValue)) { if (offset == token.Length - 1) index++; break; }
            }
            return null;
        }
    }
    public bool MustSuggestOptionValuesFor(string name) => Type == CompletionType.OptionValue && Name == name;
    public bool MustSuggestArgumentValuesFor(string name) => Type == CompletionType.ArgumentValue && Name == name;

    public CompletionInput Bind(CommandSignatureDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Input = CommandInputBinder.Bind(definition, tokens.Skip(1), false, ignoreErrors: true);
        if (CurrentIndex < 1 || CurrentIndex > tokens.Length) throw new InvalidOperationException("Current index is invalid, it must be the number of input tokens or one more.");
        Name = null; Value = "";
        var input = CurrentIndex < tokens.Length - 1 ? CommandInputBinder.Bind(definition, tokens.Skip(1).Take(CurrentIndex), false, ignoreErrors: true) : Input;
        var free = CurrentIndex >= tokens.Length;
        var relevant = tokens[free ? CurrentIndex - 1 : CurrentIndex];
        if (relevant.StartsWith('-'))
        {
            var separator = relevant.IndexOf('='); var optionToken = separator < 0 ? relevant : relevant[..separator];
            var optionValue = separator < 0 ? "" : relevant[(separator + 1)..];
            var option = FromToken(optionToken);
            if (option is null && !free) { Type = CompletionType.OptionName; Value = relevant; return this; }
            if (option?.AcceptsValue == true && !(free && Attached(relevant)))
            {
                Type = CompletionType.OptionValue; Name = option.Name;
                Value = Arr.Truthy(optionValue) ? optionValue : !optionToken.StartsWith("--", StringComparison.Ordinal) ? optionToken[2..] : "";
                return this;
            }
        }
        var previous = tokens[CurrentIndex - 1];
        if (previous.StartsWith('-') && previous.Trim('-').Length > 0 && !Attached(previous) && FromToken(previous)?.AcceptsValue == true)
        {
            Type = CompletionType.OptionValue; Name = FromToken(previous)!.Name; Value = relevant; return this;
        }
        Type = CompletionType.ArgumentValue;
        CommandArgumentDefinition? last = null;
        foreach (var argument in definition.Arguments)
        {
            last = argument;
            if (input.SuppliedArguments?.Contains(argument.Name) != true) break;
            Name = argument.Name; input.TryArgument(argument.Name, out var value);
            Value = Arr.Accessible(value) ? DataString.Read(Arr.Entries(value!).LastOrDefault().Value, strict: false) ?? "" : DataString.Read(value, strict: false) ?? "";
        }
        if (free)
        {
            if (last is not null && (input.SuppliedArguments?.Contains(last.Name) != true || last.IsArray)) Name = last.Name;
            else { Type = CompletionType.None; Name = null; }
            Value = "";
        }
        return this;

        CommandOptionDefinition? FromToken(string token)
        {
            var name = token.TrimStart('-'); if (name.Length == 0) return null;
            var option = token.StartsWith("--", StringComparison.Ordinal)
                ? definition.Options.LastOrDefault(option => option.Name == name)
                : definition.Options.LastOrDefault(option => option.Shortcut?.Split('|').Contains(name[..1], StringComparer.Ordinal) == true);
            return option?.IsHidden == true ? null : option;
        }
    }
    private static bool Attached(string token) => token.StartsWith("--", StringComparison.Ordinal) ? token.Contains('=', StringComparison.Ordinal) : token.Length > 2;
    public override string ToString() => (string.Join(' ', tokens.Select((token, index) => token + (index == CurrentIndex ? "|" : ""))) + (CurrentIndex >= tokens.Length ? " |" : "")).TrimEnd(' ', '\t', '\n', '\r', '\0', '\v');
}
