namespace LaravelDotnet.ConsoleSupport;

/// <summary>A host command contract, also usable by adapters outside the Laravel command base.</summary>
public interface IConsoleCommand
{
    CommandSignatureDefinition Definition { get; }
    IReadOnlyList<string> Aliases => [];
    bool IsHidden => false;
    string Description => "";
    string Help => "";
    IReadOnlyList<string> Usages => [];
    void Complete(CompletionInput input, CompletionSuggestions suggestions) => CommandCompletion.Complete(input.Input.BoundDefinition ?? Definition, input, suggestions);
    ValueTask<int> ExecuteAsync(CommandInput input, CommandRunner runner, TextWriter output, TextReader reader, CancellationToken cancellationToken);
}
