namespace LaravelDotnet.ConsoleSupport;

public sealed record CompletionSuggestion(string Value, string Description = "")
{
    public override string ToString() => Value;
}

/// <summary>Ordered shell suggestions, including optional descriptions and filesystem completion.</summary>
public sealed class CompletionSuggestions
{
    private readonly List<CompletionSuggestion> values = [];
    private readonly List<CommandOptionDefinition> options = [];
    public IReadOnlyList<CompletionSuggestion> Values => values.AsReadOnly();
    public IReadOnlyList<CommandOptionDefinition> Options => options.AsReadOnly();
    public string? PathSuggestion { get; private set; }
    public CompletionSuggestions SuggestValue(string value, string description = "") => SuggestValue(new CompletionSuggestion(value, description));
    public CompletionSuggestions SuggestValue(CompletionSuggestion value) { ArgumentNullException.ThrowIfNull(value); values.Add(value); return this; }
    public CompletionSuggestions SuggestValues(IEnumerable<string> suggestions) { foreach (var value in suggestions) SuggestValue(value); return this; }
    public CompletionSuggestions SuggestOption(CommandOptionDefinition option) { ArgumentNullException.ThrowIfNull(option); if (!option.IsHidden) options.Add(option); return this; }
    public CompletionSuggestions SuggestOptions(IEnumerable<CommandOptionDefinition> suggestions) { foreach (var option in suggestions) SuggestOption(option); return this; }
    public CompletionSuggestions SuggestPaths() { PathSuggestion = "paths"; return this; }
    public CompletionSuggestions SuggestDirectories() { PathSuggestion ??= "directories"; return this; }

    public string Format(string shell)
    {
        if (shell is not ("bash" or "fish" or "zsh")) throw new ArgumentException($"Unsupported completion shell \"{shell}\".", nameof(shell));
        var described = shell != "bash";
        var lines = values.Select(value => value.Value + (described && value.Description is not ("" or "0") ? "\t" + value.Description : "")).ToList();
        foreach (var option in options)
        {
            var description = described && option.Description is not ("" or "0") ? "\t" + option.Description : "";
            lines.Add("--" + option.Name + description);
            if (option.IsNegatable) lines.Add("--no-" + option.Name + description);
        }
        return string.Join('\n', lines) + (shell == "fish" ? "" : "\n");
    }
}
